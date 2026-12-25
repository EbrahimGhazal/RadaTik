using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace RadaTik.Services.Payments.ShamCash;

public sealed class ShamCashEpayClient(
    IHttpClientFactory httpClientFactory,
    IOptions<ShamCashEpayOptions> optionsAccessor) : IShamCashEpayClient
{
    public const string HttpClientName = "ShamCashEpay";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ShamCashEpayOptions _options = optionsAccessor.Value;

    public bool IsReady => _options.IsConfigured;

    public async Task<ShamCashBill> CreateBillAsync(
        ShamCashCreateBillRequest request,
        CancellationToken ct = default)
    {
        Dictionary<string, object> payload = new()
        {
            ["billNo"] = request.BillNo,
            ["amount"] = request.Amount,
            ["currencyId"] = request.CurrencyId,
            ["callbackUrl"] = request.CallbackUrl,
            ["redirectUrl"] = request.RedirectUrl
        };
        if (!string.IsNullOrWhiteSpace(request.Note))
        {
            payload["note"] = request.Note.Trim();
        }

        try
        {
            return await CallAsync<ShamCashBill>(
                ShamCashEpayApiContract.Endpoints.CreateBill,
                payload,
                ct);
        }
        catch (ShamCashEpayException ex) when (ex.Code == ShamCashEpayApiContract.ResultCode.BillNoAlreadyExists)
        {
            return await GetBillAsync(request.BillNo, ct);
        }
    }

    public Task<ShamCashBill> GetBillAsync(string billNo, CancellationToken ct = default) =>
        CallAsync<ShamCashBill>(
            ShamCashEpayApiContract.Endpoints.GetBillInfo,
            new { billNo },
            ct);

    public ShamCashWebhookEvent ParseWebhook(string rawBody)
    {
        EnsureReady();
        byte[] key = ShamCashJwe.DecodeSecretKey(_options.SecretKey);
        using JsonDocument doc = JsonDocument.Parse(rawBody);
        if (!doc.RootElement.TryGetProperty("encData", out JsonElement enc) ||
            enc.ValueKind != JsonValueKind.String)
        {
            throw new ShamCashEpayException("decode", "Webhook body is missing encData");
        }

        JsonElement payload = ShamCashJwe.Decrypt(
            key,
            enc.GetString()!,
            DateTimeOffset.UtcNow,
            _options.ClockSkewSeconds);

        string billNo = payload.GetProperty("billNo").GetString()
                        ?? throw new ShamCashEpayException("decode", "Webhook missing billNo");
        int statusId = payload.GetProperty("statusId").GetInt32();
        if (statusId is not (ShamCashEpayApiContract.BillStatus.Paid
            or ShamCashEpayApiContract.BillStatus.Expired))
        {
            throw new ShamCashEpayException("decode", "Webhook statusId unexpected");
        }

        long? tranId = null;
        if (payload.TryGetProperty("tranId", out JsonElement tranEl) &&
            tranEl.ValueKind is JsonValueKind.Number)
        {
            tranId = tranEl.GetInt64();
        }

        long exp = payload.GetProperty("exp").GetInt64();
        long iat = payload.TryGetProperty("iat", out JsonElement iatEl) &&
                   iatEl.ValueKind == JsonValueKind.Number
            ? iatEl.GetInt64()
            : exp - _options.TokenTtlSeconds;

        return new ShamCashWebhookEvent
        {
            BillNo = billNo,
            TranId = tranId,
            StatusId = statusId,
            Iat = iat,
            Exp = exp
        };
    }

    private async Task<T> CallAsync<T>(string endpoint, object payload, CancellationToken ct)
    {
        EnsureReady();
        byte[] key = ShamCashJwe.DecodeSecretKey(_options.SecretKey);
        string encData = ShamCashJwe.Encrypt(
            key,
            payload,
            DateTimeOffset.UtcNow,
            _options.TokenTtlSeconds);

        string body = JsonSerializer.Serialize(new
        {
            agentKey = _options.AgentKey,
            encData
        });

        HttpClient http = httpClientFactory.CreateClient(HttpClientName);
        using HttpRequestMessage msg = new(
            HttpMethod.Post,
            ShamCashEpayApiContract.EndpointUrl(_options.BaseUrl, endpoint))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        msg.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        string text;
        try
        {
            response = await http.SendAsync(msg, ct);
            text = await response.Content.ReadAsStringAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new ShamCashEpayException(
                "network",
                $"Request to ShamCash {endpoint} failed",
                ex);
        }

        if ((int)response.StatusCode != 200)
        {
            string message = TryReadMessage(text) ?? $"HTTP {(int)response.StatusCode} from ShamCash";
            throw new ShamCashEpayException(
                "http",
                message,
                httpStatus: (int)response.StatusCode);
        }

        ShamCashEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<ShamCashEnvelope>(text, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new ShamCashEpayException("decode", "Response is not a ShamCash envelope", ex);
        }

        if (envelope == null)
        {
            throw new ShamCashEpayException("decode", "Response is not a ShamCash envelope");
        }

        if (envelope.Result != ShamCashEpayApiContract.ResultCode.Success || !envelope.Succeeded)
        {
            throw new ShamCashEpayException(
                "api",
                envelope.Message ?? $"ShamCash error {envelope.Result}",
                code: envelope.Result,
                httpStatus: 200);
        }

        if (envelope.Data is null || envelope.Data.Value.ValueKind == JsonValueKind.Null)
        {
            throw new ShamCashEpayException("decode", "ShamCash success response has no data");
        }

        T? data = envelope.Data.Value.Deserialize<T>(JsonOptions);
        return data ?? throw new ShamCashEpayException("decode", "Failed to decode ShamCash data");
    }

    private void EnsureReady()
    {
        if (!_options.IsConfigured)
        {
            throw new ShamCashEpayException(
                "validation",
                "ShamCash E-Pay is not configured (Enabled + AgentKey + SecretKey + BaseUrl).");
        }

        if (!_options.IsStaging &&
            string.Equals(_options.Environment, "Production", StringComparison.OrdinalIgnoreCase) == false)
        {
            // Production فقط بعد Staging صريح
        }
    }

    private static string? TryReadMessage(string text)
    {
        try
        {
            ShamCashEnvelope? env = JsonSerializer.Deserialize<ShamCashEnvelope>(text, JsonOptions);
            return string.IsNullOrWhiteSpace(env?.Message) ? null : env!.Message;
        }
        catch
        {
            return null;
        }
    }
}
