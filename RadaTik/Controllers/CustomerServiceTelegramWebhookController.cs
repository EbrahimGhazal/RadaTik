using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RadaTik.Security;
using RadaTik.Services.CustomerService;

namespace RadaTik.Controllers;

/// <summary>
/// استقبال تحديثات بوت تيليغرام. اضبط Webhook على:
/// POST /api/cs/telegram/{tokenSuffix}
/// حيث tokenSuffix = آخر 12 حرفاً من توكن البوت (أو التوكن كاملاً).
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/cs/telegram")]
public sealed class CustomerServiceTelegramWebhookController(
    ICustomerServiceOpsService ops,
    ILogger<CustomerServiceTelegramWebhookController> logger) : ControllerBase
{
    [HttpPost("{tokenSuffix}")]
    [EnableRateLimiting(AbuseProtectionExtensions.ApiWritePolicy)]
    public async Task<IActionResult> Receive(
        string tokenSuffix,
        [FromServices] IConfiguration configuration,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(tokenSuffix) || tokenSuffix.Length < 8)
        {
            return BadRequest();
        }

        string? expectedSecret = configuration["CustomerService:TelegramWebhookSecret"];
        IHostEnvironment environment = HttpContext.RequestServices.GetRequiredService<IHostEnvironment>();
        if (string.IsNullOrWhiteSpace(expectedSecret))
        {
            if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
            {
                return Unauthorized();
            }
        }
        else
        {
            string provided = Request.Headers["X-Telegram-Bot-Api-Secret-Token"].ToString();
            if (!FixedTimeEquals(provided, expectedSecret))
            {
                return Unauthorized();
            }
        }

        string json;
        using (StreamReader reader = new(Request.Body))
        {
            json = await reader.ReadToEndAsync(ct);
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            return Ok();
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (!root.TryGetProperty("message", out JsonElement message))
            {
                return Ok();
            }

            long chatId = 0;
            if (message.TryGetProperty("chat", out JsonElement chat)
                && chat.TryGetProperty("id", out JsonElement idEl))
            {
                chatId = idEl.ValueKind == JsonValueKind.Number
                    ? idEl.GetInt64()
                    : long.TryParse(idEl.GetString(), out long parsed) ? parsed : 0;
            }

            string? text = message.TryGetProperty("text", out JsonElement textEl)
                ? textEl.GetString()
                : null;

            if (chatId == 0 || string.IsNullOrWhiteSpace(text))
            {
                return Ok();
            }

            CustomerServiceActionResult result = await ops.IngestTelegramUpdateAsync(
                tokenSuffix, chatId, text, ct);
            if (!result.Ok)
            {
                logger.LogInformation("Telegram ingest skipped: {Message}", result.Message);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Telegram webhook parse/ingest failed");
        }

        return Ok();
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        byte[] leftBytes = System.Text.Encoding.UTF8.GetBytes(left ?? string.Empty);
        byte[] rightBytes = System.Text.Encoding.UTF8.GetBytes(right ?? string.Empty);
        if (leftBytes.Length != rightBytes.Length)
        {
            return false;
        }

        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }
}
