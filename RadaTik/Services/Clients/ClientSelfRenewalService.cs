using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;

namespace RadaTik.Services.Clients;

/// <summary>
/// تجديد المحفظة يمر عبر منسّق البوابة حتى تُكتب حركة الدفع وعمولة التحصيل مع قفل الصف.
/// </summary>
public sealed class ClientSelfRenewalService(
    ApplicationDbContext context,
    IClientPortalSelfRenewOrchestrator orchestrator)
    : ApplicationServiceBase(context), IClientSelfRenewalService
{
    public async Task<ClientOperationOutcome> RenewFromWalletAsync(
        int clientId,
        string? actorUserId = null,
        CancellationToken ct = default)
    {
        string? actor = string.IsNullOrWhiteSpace(actorUserId) ? null : actorUserId.Trim();
        if (actor == null)
        {
            actor = await Db.Users.AsNoTracking()
                .Where(u => u.ClientId == clientId)
                .Select(u => u.Id)
                .FirstOrDefaultAsync(ct);
        }

        if (string.IsNullOrWhiteSpace(actor))
        {
            return ClientOperationOutcome.Fail("يرجى تسجيل الدخول.");
        }

        ClientPortalSelfRenewOutcome outcome = await orchestrator.ExecuteAsync(
            new ClientPortalSelfRenewCommand
            {
                ClientId = clientId,
                ActorUserId = actor
            },
            ct);

        if (outcome.Status == ClientPortalSelfRenewStatus.Success)
        {
            return ClientOperationOutcome.Success(outcome.Message ?? "تم تجديد الاشتراك.");
        }

        return ClientOperationOutcome.Fail(outcome.Message ?? "تعذر تجديد الاشتراك.");
    }
}
