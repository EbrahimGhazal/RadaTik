using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

public sealed class ClientExpirationQueryService(ApplicationDbContext context)
    : ApplicationServiceBase(context), IClientExpirationQueryService
{
    public async Task<ClientExpiredAccountsPageModel> BuildExpiredAccountsPageAsync(int networkId, CancellationToken ct = default)
    {
        DateTime today = DateTime.Now.Date;
        List<Client> expiredAccounts = await Db.Clients
            .Where(c => c.NetworkId == networkId
                && c.AccountExpirationDate.HasValue
                && c.AccountExpirationDate.Value.Date < today)
            .Include(c => c.Profile)
            .Include(c => c.MikroTikServer)
            .Include(c => c.Receiver)
            .OrderBy(c => c.AccountExpirationDate)
            .ToListAsync(ct);

        return new ClientExpiredAccountsPageModel
        {
            Accounts = expiredAccounts,
            TotalExpired = expiredAccounts.Count,
            ActiveExpired = expiredAccounts.Count(c => c.IsActive),
            DisabledExpired = expiredAccounts.Count(c => !c.IsActive)
        };
    }

    public async Task<ClientExpiringSoonPageModel> BuildExpiringIn3DaysPageAsync(int networkId, CancellationToken ct = default)
    {
        DateTime today = DateTime.Now.Date;
        DateTime in3Days = today.AddDays(3);

        List<Client> expiringAccounts = await Db.Clients
            .Where(c => c.NetworkId == networkId
                && c.AccountExpirationDate.HasValue
                && c.AccountExpirationDate.Value.Date >= today
                && c.AccountExpirationDate.Value.Date <= in3Days
                && c.IsActive)
            .Include(c => c.Profile)
            .Include(c => c.MikroTikServer)
            .Include(c => c.Receiver)
            .OrderBy(c => c.AccountExpirationDate)
            .ToListAsync(ct);

        return BuildExpiringSoonPageModel(expiringAccounts, today, horizonDays: 3);
    }

    public async Task<ClientExpiringSoonPageModel> BuildExpiringIn7DaysPageAsync(int networkId, CancellationToken ct = default)
    {
        // يطابق عدّاد لوحة التحكم: بعد الآن وحتى +7 أيام (يشمل غير النشطين).
        DateTime now = DateTime.Now;
        DateTime end = now.AddDays(7);
        DateTime today = now.Date;

        List<Client> expiringAccounts = await Db.Clients
            .Where(c => c.NetworkId == networkId
                && c.AccountExpirationDate.HasValue
                && c.AccountExpirationDate.Value > now
                && c.AccountExpirationDate.Value <= end)
            .Include(c => c.Profile)
            .Include(c => c.MikroTikServer)
            .Include(c => c.Receiver)
            .OrderBy(c => c.AccountExpirationDate)
            .ToListAsync(ct);

        return BuildExpiringSoonPageModel(expiringAccounts, today, horizonDays: 7);
    }

    private static ClientExpiringSoonPageModel BuildExpiringSoonPageModel(
        List<Client> expiringAccounts,
        DateTime today,
        int horizonDays)
    {
        return new ClientExpiringSoonPageModel
        {
            Accounts = expiringAccounts,
            TotalExpiring = expiringAccounts.Count,
            ExpiringToday = expiringAccounts.Count(c => c.AccountExpirationDate!.Value.Date == today),
            ExpiringTomorrow = expiringAccounts.Count(c => c.AccountExpirationDate!.Value.Date == today.AddDays(1)),
            ExpiringIn2Days = expiringAccounts.Count(c => c.AccountExpirationDate!.Value.Date == today.AddDays(2)),
            ExpiringIn3Days = expiringAccounts.Count(c => c.AccountExpirationDate!.Value.Date == today.AddDays(3)),
            ExpiringIn4To7Days = expiringAccounts.Count(c =>
            {
                DateTime d = c.AccountExpirationDate!.Value.Date;
                return d >= today.AddDays(4) && d <= today.AddDays(7);
            }),
            HorizonDays = horizonDays
        };
    }
}
