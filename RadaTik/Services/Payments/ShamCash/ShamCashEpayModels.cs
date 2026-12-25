using System.Text.Json.Serialization;

namespace RadaTik.Services.Payments.ShamCash;

public sealed class ShamCashCreateBillRequest
{
    public required string BillNo { get; init; }
    public required string Amount { get; init; }
    public required int CurrencyId { get; init; }
    public required string CallbackUrl { get; init; }
    public required string RedirectUrl { get; init; }
    public string? Note { get; init; }
}

public sealed class ShamCashBill
{
    [JsonPropertyName("statusId")]
    public int StatusId { get; set; }

    [JsonPropertyName("statusName")]
    public string? StatusName { get; set; }

    [JsonPropertyName("billNo")]
    public string BillNo { get; set; } = string.Empty;

    [JsonPropertyName("amount")]
    public decimal Amount { get; set; }

    [JsonPropertyName("currencyId")]
    public int CurrencyId { get; set; }

    [JsonPropertyName("createdDate")]
    public string? CreatedDate { get; set; }

    [JsonPropertyName("createdTime")]
    public string? CreatedTime { get; set; }

    [JsonPropertyName("tranId")]
    public long? TranId { get; set; }

    [JsonPropertyName("paymentUrl")]
    public string? PaymentUrl { get; set; }

    [JsonPropertyName("rem")]
    public string? Rem { get; set; }
}

public sealed class ShamCashWebhookEvent
{
    public required string BillNo { get; init; }
    public long? TranId { get; init; }
    public int StatusId { get; init; }
    public long Iat { get; init; }
    public long Exp { get; init; }
}

public sealed class ShamCashEnvelope
{
    [JsonPropertyName("result")]
    public int Result { get; set; }

    [JsonPropertyName("succeeded")]
    public bool Succeeded { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("data")]
    public System.Text.Json.JsonElement? Data { get; set; }
}
