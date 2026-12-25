using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RadaTik.Services.Payments.ShamCash;

namespace RadaTik.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/webhooks/shamcash")]
public sealed class ShamCashWebhookController(
    IShamCashEpayClient epay,
    IShamCashApiSettlementService settlement,
    IOptions<ShamCashEpayOptions> optionsAccessor,
    ILogger<ShamCashWebhookController> logger) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(CancellationToken ct)
    {
        ShamCashEpayOptions options = optionsAccessor.Value;
        if (!options.IsConfigured)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        string raw;
        using (StreamReader reader = new(Request.Body, Encoding.UTF8))
        {
            raw = await reader.ReadToEndAsync(ct);
        }

        ShamCashWebhookEvent ev;
        try
        {
            ev = epay.ParseWebhook(raw);
        }
        catch (ShamCashEpayException ex)
        {
            logger.LogWarning(ex, "ShamCash webhook rejected: {Kind}", ex.Kind);
            return BadRequest();
        }

        try
        {
            if (ev.StatusId == ShamCashEpayApiContract.BillStatus.Paid)
            {
                await settlement.SettlePaidAsync(ev.BillNo, ev.TranId, raw, ct);
            }
            else if (ev.StatusId == ShamCashEpayApiContract.BillStatus.Expired)
            {
                await settlement.MarkExpiredAsync(ev.BillNo, raw, ct);
            }

            return Ok();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "ShamCash webhook handler failed for bill {BillNo}", ev.BillNo);
            return StatusCode(StatusCodes.Status500InternalServerError);
        }
    }
}
