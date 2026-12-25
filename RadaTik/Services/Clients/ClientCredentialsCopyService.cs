using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services.Clients;

public sealed class ClientCredentialsCopyService(
    ApplicationDbContext context,
    ILogger<ClientCredentialsCopyService> logger)
    : ApplicationServiceBase(context), IClientCredentialsCopyService
{
    public async Task<ClientCopyCredentialsResult> GetCredentialsAsync(
        int networkId,
        int clientId,
        CancellationToken ct = default)
    {
        List<int> companyScope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
            Db, networkId, ct);

        Client? client = await Db.Clients
            .AsNoTracking()
            .FirstOrDefaultAsync(
                c => c.Id == clientId
                     && c.NetworkId.HasValue
                     && companyScope.Contains(c.NetworkId.Value),
                ct);
        if (client == null)
        {
            return ClientCopyCredentialsResult.Fail("المشترك غير موجود.");
        }

        string userName = (client.UserName ?? string.Empty).Trim();
        string? password = null;
        try
        {
            password = SensitiveDataProtector.ToPlaintext(client.Password);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر فك تشفير كلمة سر المشترك {ClientId} للنسخ", clientId);
        }

        return ClientCopyCredentialsResult.Ok(userName, password);
    }
}
