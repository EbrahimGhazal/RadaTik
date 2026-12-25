using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

public sealed class ClientRowSnapshotService(ApplicationDbContext context)
    : ApplicationServiceBase(context), IClientRowSnapshotService
{
    public async Task<IReadOnlyList<ClientRowSnapshotItem>> GetRowsAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        CancellationToken ct = default)
    {
        int[] ids = (clientIds ?? Array.Empty<int>())
            .Where(id => id > 0)
            .Distinct()
            .Take(200)
            .ToArray();
        if (ids.Length == 0)
        {
            return Array.Empty<ClientRowSnapshotItem>();
        }

        var clients = await Db.Clients
            .AsNoTracking()
            .Where(c => c.NetworkId == networkId && ids.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                c.IsActive,
                c.ConnectionStatus,
                c.AccountExpirationDate,
                c.LastRenewalDate,
                ProfileName = c.Profile != null ? c.Profile.Name : c.ProfileName
            })
            .ToListAsync(ct);

        int cutoff = await SubscriptionCutoff.LoadCompanyMinutesAsync(Db, networkId);
        DateTime now = SubscriptionCutoff.Now();

        return clients.Select(c =>
        {
            SubscriptionRemainingDisplay.Result? remaining =
                SubscriptionRemainingDisplay.FromExpiration(c.AccountExpirationDate, now, cutoff);
            bool isPending = string.Equals(
                c.ConnectionStatus,
                EmployeeApprovalStates.PendingClientConnectionStatus,
                StringComparison.OrdinalIgnoreCase);

            return new ClientRowSnapshotItem
            {
                Id = c.Id,
                IsActive = c.IsActive,
                IsPending = isPending,
                ConnectionStatus = c.ConnectionStatus,
                ProfileName = string.IsNullOrWhiteSpace(c.ProfileName) ? "غير محدد" : c.ProfileName!,
                ExpirationDisplay = c.AccountExpirationDate?.ToString("yyyy/MM/dd") ?? "-",
                LastRenewalDisplay = c.LastRenewalDate?.ToString("yyyy/MM/dd") ?? "-",
                RemainingText = remaining?.Text,
                RemainingTitle = remaining?.Title,
                RemainingTone = remaining?.Tone,
                RemainingUsesClock = remaining?.UsesClockPrecision ?? false
            };
        }).ToList();
    }
}
