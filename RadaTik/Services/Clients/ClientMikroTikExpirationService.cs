using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.MikroTik;

namespace RadaTik.Services.Clients;

public sealed class ClientMikroTikExpirationService(
    ApplicationDbContext context,
    IMikroTikPppoeUserService mikroTikUsers)
    : ApplicationServiceBase(context), IClientMikroTikExpirationService
{
    private readonly IMikroTikPppoeUserService _mikroTik = mikroTikUsers;

    public async Task<ClientOperationOutcome> SetAccountExpirationDateAsync(
        int clientId,
        int networkId,
        DateTime expirationDate,
        CancellationToken ct = default)
    {
        Client? client = await ClientMikroTikLifecycleSupport.LoadClientAsync(Db, clientId, networkId, ct);
        if (client == null)
        {
            return ClientOperationOutcome.NotFoundClient();
        }

        // تاريخ الانتهاء يُدار من قاعدة البيانات (إيقاف المنتهي يتم لاحقاً عبر فحص النظام).
        // تجنّب اتصال MikroTik لكل سجل لأنه كان يبطئ التحديث الجماعي بشدة.
        DateTime dateOnly = expirationDate.Date;
        client.AccountExpirationDate = dateOnly;
        ClientMikroTikLifecycleSupport.MarkClientActiveAfterRenewal(client);
        client.LastUpdated = AppClock.Now;
        Db.Update(client);
        await Db.SaveChangesAsync(ct);

        return ClientOperationOutcome.Success($"تم تعيين تاريخ الانتهاء إلى {dateOnly:yyyy/MM/dd}");
    }

    public async Task<BulkExpirationUpdateResult> BulkSetAccountExpirationAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        DateTime expirationDate,
        bool applyToAllInNetwork,
        CancellationToken ct = default)
    {
        DateTime dateOnly = expirationDate.Date;
        DateTime now = SubscriptionCutoff.Now();
        int cutoff = await SubscriptionCutoff.LoadCompanyMinutesAsync(Db, networkId, ct);
        bool reactivate = SubscriptionCutoff.ResolveDeadline(dateOnly, cutoff) > now;

        IQueryable<Client> query = Db.Clients.Where(c => c.NetworkId == networkId);
        int requested;

        if (applyToAllInNetwork)
        {
            requested = await query.CountAsync(ct);
        }
        else
        {
            int[] ids = (clientIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToArray();
            if (ids.Length == 0)
            {
                return BulkExpirationUpdateResult.Fail("لم يتم تحديد أي مشترك.");
            }

            requested = ids.Length;
            query = query.Where(c => ids.Contains(c.Id));
        }

        if (requested <= 0)
        {
            return BulkExpirationUpdateResult.Fail("لا يوجد مشتركين لتحديثهم.");
        }

        // تحديث جماعي واحد في SQL بدل طلب لكل مشترك + اتصال MikroTik.
        // إن كان التاريخ الجديد في المستقبل: أعد تفعيل الحالة الإدارية لتجنّب «معطّل + متصل».
        int updated = reactivate
            ? await query.ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(c => c.AccountExpirationDate, dateOnly)
                    .SetProperty(c => c.IsActive, true)
                    .SetProperty(c => c.ConnectionStatus, "مفعل")
                    .SetProperty(c => c.LastUpdated, now),
                ct)
            : await query.ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(c => c.AccountExpirationDate, dateOnly)
                    .SetProperty(c => c.LastUpdated, now),
                ct);

        string message = $"تم تحديث تاريخ الانتهاء إلى {dateOnly:yyyy/MM/dd} لـ {updated} مشتركاً خلال ثوانٍ.";
        if (reactivate && updated > 0)
        {
            message += " وتم إعادة تفعيل المشتركين لأن الاشتراك أصبح ساريًا.";
        }

        return BulkExpirationUpdateResult.Ok(updated, requested, message);
    }

    public async Task<int> HealInactiveClientsWithValidExpirationAsync(CancellationToken ct = default)
    {
        DateTime now = AppClock.Now;
        List<Client> candidates = await Db.Clients
            .Where(c => !c.IsActive && c.AccountExpirationDate != null)
            .ToListAsync(ct);

        if (candidates.Count == 0)
        {
            return 0;
        }

        Dictionary<int, int> cutoffByNetwork = await LoadCutoffMinutesByNetworkAsync(ct);
        List<Client> clients = candidates
            .Where(c => c.AccountExpirationDate.HasValue
                && SubscriptionCutoff.ResolveDeadline(
                    c.AccountExpirationDate.Value,
                    cutoffByNetwork.GetValueOrDefault(c.NetworkId ?? 0, SubscriptionCutoff.DefaultMinutes)) > now)
            .ToList();

        if (clients.Count == 0)
        {
            return 0;
        }

        foreach (Client client in clients)
        {
            client.IsActive = true;
            client.ConnectionStatus = "مفعل";
            client.LastUpdated = now;
        }

        await Db.SaveChangesAsync(ct);

        // فعّل على MikroTik مباشرة حتى لا يبقى السرّ معطّلاً بينما القاعدة مفعّلة.
        foreach (Client client in clients)
        {
            if (client.MikroTikServerId is not int serverId || serverId <= 0 || string.IsNullOrWhiteSpace(client.UserName))
            {
                continue;
            }

            try
            {
                await _mikroTik.EnablePPPoEUser(serverId, client.UserName);
            }
            catch
            {
                // تُعاد المحاولة في الدورة التالية أو عبر زر المزامنة.
            }
        }

        return clients.Count;
    }

    private async Task<Dictionary<int, int>> LoadCutoffMinutesByNetworkAsync(CancellationToken ct)
    {
        var rows = await Db.Networks.AsNoTracking()
            .Select(n => new { n.Id, n.ParentNetworkId, n.SubscriptionCutoffMinutes })
            .ToListAsync(ct);
        Dictionary<int, (int? ParentId, int Minutes)> byId = rows.ToDictionary(
            r => r.Id,
            r => ((int?)r.ParentNetworkId, r.SubscriptionCutoffMinutes));
        Dictionary<int, int> map = new();
        foreach (var row in rows)
        {
            int companyId = row.Id;
            int guard = 0;
            while (byId.TryGetValue(companyId, out (int? ParentId, int Minutes) info)
                   && info.ParentId is int parent
                   && parent > 0
                   && guard++ < 8)
            {
                companyId = parent;
            }

            int minutes = byId.TryGetValue(companyId, out (int? ParentId, int Minutes) company)
                ? SubscriptionCutoff.Normalize(company.Minutes)
                : SubscriptionCutoff.DefaultMinutes;
            map[row.Id] = minutes;
        }

        return map;
    }
}
