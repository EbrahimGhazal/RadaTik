using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

public sealed class TemporarySpeedScheduleService : ITemporarySpeedScheduleService
{
    private readonly ApplicationDbContext _db;
    private readonly IClientMikroTikLifecycleService _lifecycle;
    private readonly ILogger<TemporarySpeedScheduleService> _logger;

    public TemporarySpeedScheduleService(
        ApplicationDbContext db,
        IClientMikroTikLifecycleService lifecycle,
        ILogger<TemporarySpeedScheduleService> logger)
    {
        _db = db;
        _lifecycle = lifecycle;
        _logger = logger;
    }

    public async Task<TemporarySpeedScheduleResult> ScheduleAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        int temporaryProfileId,
        DateTime endsAt,
        string? createdByUserId,
        string? notes,
        bool replaceExisting = true,
        CancellationToken ct = default)
    {
        int[] ids = (clientIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return TemporarySpeedScheduleResult.Fail("لم يتم تحديد أي مشترك.");
        }

        if (temporaryProfileId <= 0)
        {
            return TemporarySpeedScheduleResult.Fail("الرجاء اختيار بروفايل مؤقت صالح.");
        }

        DateTime now = AppClock.Now;
        if (endsAt <= now.AddMinutes(1))
        {
            return TemporarySpeedScheduleResult.Fail("يجب أن يكون وقت الانتهاء بعد دقيقة على الأقل.");
        }

        List<Client> clients = await _db.Clients
            .Where(c => c.NetworkId == networkId && ids.Contains(c.Id))
            .ToListAsync(ct);

        if (clients.Count == 0)
        {
            return TemporarySpeedScheduleResult.Fail("لا يوجد مشتركين ضمن الشبكة الحالية.");
        }

        List<ClientTemporarySpeedSchedule> active = await _db.ClientTemporarySpeedSchedules
            .Where(s => s.NetworkId == networkId
                        && s.Status == ClientTemporarySpeedStatus.Active
                        && ids.Contains(s.ClientId))
            .ToListAsync(ct);

        if (active.Count > 0 && !replaceExisting)
        {
            return TemporarySpeedScheduleResult.Fail(
                "بعض المحددين لديهم سرعة مؤقتة نشطة. ألغِها أولاً أو فعّل الاستبدال.");
        }

        // عند الاستبدال: نُبقي OriginalProfileId من الجدول النشط (السرعة الحقيقية السابقة).
        Dictionary<int, int> originalByClient = active
            .GroupBy(s => s.ClientId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Id).First().OriginalProfileId);

        foreach (ClientTemporarySpeedSchedule old in active)
        {
            old.Status = ClientTemporarySpeedStatus.Cancelled;
            old.CompletedAt = now;
            old.Notes = string.IsNullOrWhiteSpace(old.Notes)
                ? "أُلغي لاستبداله بجدولة جديدة"
                : old.Notes + " | أُلغي لاستبداله بجدولة جديدة";
        }

        List<ClientTemporarySpeedSchedule> created = new();
        foreach (Client client in clients)
        {
            int originalId = originalByClient.TryGetValue(client.Id, out int kept)
                ? kept
                : client.ProfileId;

            if (originalId <= 0)
            {
                return TemporarySpeedScheduleResult.Fail(
                    $"المشترك «{client.Name}» بلا بروفايل أصلي صالح.");
            }

            if (temporaryProfileId == originalId)
            {
                return TemporarySpeedScheduleResult.Fail(
                    $"البروفايل المؤقت مطابق للسرعة الحالية للمشترك «{client.Name}».");
            }

            created.Add(new ClientTemporarySpeedSchedule
            {
                ClientId = client.Id,
                NetworkId = networkId,
                OriginalProfileId = originalId,
                TemporaryProfileId = temporaryProfileId,
                StartsAt = now,
                EndsAt = endsAt,
                Status = ClientTemporarySpeedStatus.Active,
                CreatedByUserId = createdByUserId,
                Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
            });
        }

        _db.ClientTemporarySpeedSchedules.AddRange(created);
        await _db.SaveChangesAsync(ct);

        BulkChangeProfileResult apply = await _lifecycle.BulkChangeProfileAsync(
            networkId,
            ids,
            temporaryProfileId,
            perClientServerIds: null,
            ct);

        if (!apply.Success)
        {
            foreach (ClientTemporarySpeedSchedule row in created)
            {
                row.Status = ClientTemporarySpeedStatus.Failed;
                row.CompletedAt = AppClock.Now;
                row.LastError = apply.Message;
            }

            await _db.SaveChangesAsync(ct);
            return TemporarySpeedScheduleResult.Fail(
                "تعذر تطبيق السرعة المؤقتة: " + apply.Message,
                apply.Errors);
        }

        return TemporarySpeedScheduleResult.Ok(
            $"تم جدولة سرعة مؤقتة لـ {created.Count} مشترك حتى {endsAt:yyyy/MM/dd HH:mm}.",
            scheduled: created.Count);
    }

    public async Task<TemporarySpeedScheduleResult> RevertNowAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        bool markCancelled,
        CancellationToken ct = default)
    {
        int[] ids = (clientIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return TemporarySpeedScheduleResult.Fail("لم يتم تحديد أي مشترك.");
        }

        List<ClientTemporarySpeedSchedule> active = await _db.ClientTemporarySpeedSchedules
            .Where(s => s.NetworkId == networkId
                        && s.Status == ClientTemporarySpeedStatus.Active
                        && ids.Contains(s.ClientId))
            .OrderBy(s => s.Id)
            .ToListAsync(ct);

        if (active.Count == 0)
        {
            return TemporarySpeedScheduleResult.Fail("لا توجد سرعة مؤقتة نشطة للمحددين.");
        }

        int reverted = 0;
        List<string> errors = new();

        foreach (IGrouping<int, ClientTemporarySpeedSchedule> group in active.GroupBy(s => s.OriginalProfileId))
        {
            int[] groupClientIds = group.Select(s => s.ClientId).Distinct().ToArray();
            BulkChangeProfileResult result = await _lifecycle.BulkChangeProfileAsync(
                networkId,
                groupClientIds,
                group.Key,
                perClientServerIds: null,
                ct);

            DateTime doneAt = AppClock.Now;
            foreach (ClientTemporarySpeedSchedule row in group)
            {
                if (result.Success)
                {
                    row.Status = markCancelled
                        ? ClientTemporarySpeedStatus.Cancelled
                        : ClientTemporarySpeedStatus.Reverted;
                    row.CompletedAt = doneAt;
                    row.LastError = null;
                    reverted++;
                }
                else
                {
                    row.Status = ClientTemporarySpeedStatus.Failed;
                    row.CompletedAt = doneAt;
                    row.LastError = result.Message;
                    errors.Add($"#{row.ClientId}: {result.Message}");
                }
            }
        }

        await _db.SaveChangesAsync(ct);

        if (reverted == 0)
        {
            return TemporarySpeedScheduleResult.Fail("تعذر استعادة السرعة الأصلية.", errors);
        }

        string verb = markCancelled ? "إلغاء" : "استعادة";
        return new TemporarySpeedScheduleResult
        {
            Success = true,
            Message = $"تم {verb} السرعة المؤقتة لـ {reverted} مشترك.",
            RevertedCount = reverted,
            FailedCount = errors.Count,
            Errors = errors
        };
    }

    public async Task<int> ProcessDueRevertsAsync(CancellationToken ct = default)
    {
        DateTime now = AppClock.Now;
        List<ClientTemporarySpeedSchedule> due = await _db.ClientTemporarySpeedSchedules
            .Where(s => s.Status == ClientTemporarySpeedStatus.Active && s.EndsAt <= now)
            .OrderBy(s => s.EndsAt)
            .Take(200)
            .ToListAsync(ct);

        if (due.Count == 0)
        {
            return 0;
        }

        int total = 0;
        foreach (IGrouping<int, ClientTemporarySpeedSchedule> byNetwork in due.GroupBy(s => s.NetworkId))
        {
            TemporarySpeedScheduleResult result = await RevertNowAsync(
                byNetwork.Key,
                byNetwork.Select(s => s.ClientId).Distinct().ToArray(),
                markCancelled: false,
                ct);
            total += result.RevertedCount;
            if (!result.Success)
            {
                _logger.LogWarning(
                    "Temporary speed revert batch failed for network {NetworkId}: {Message}",
                    byNetwork.Key,
                    result.Message);
            }
        }

        return total;
    }

    public async Task CancelActiveForClientsAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        string? reason,
        int? keepIfTemporaryProfileId = null,
        CancellationToken ct = default)
    {
        int[] ids = (clientIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        IQueryable<ClientTemporarySpeedSchedule> query = _db.ClientTemporarySpeedSchedules
            .Where(s => s.NetworkId == networkId
                        && s.Status == ClientTemporarySpeedStatus.Active
                        && ids.Contains(s.ClientId));

        if (keepIfTemporaryProfileId is int keepId && keepId > 0)
        {
            query = query.Where(s => s.TemporaryProfileId != keepId);
        }

        List<ClientTemporarySpeedSchedule> active = await query.ToListAsync(ct);

        if (active.Count == 0)
        {
            return;
        }

        DateTime now = AppClock.Now;
        string note = string.IsNullOrWhiteSpace(reason)
            ? "أُلغي بسبب تغيير بروفايل يدوي"
            : reason.Trim();

        foreach (ClientTemporarySpeedSchedule row in active)
        {
            row.Status = ClientTemporarySpeedStatus.Cancelled;
            row.CompletedAt = now;
            row.Notes = string.IsNullOrWhiteSpace(row.Notes) ? note : row.Notes + " | " + note;
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<TemporarySpeedActiveItem>> GetActiveForNetworkAsync(
        int networkId,
        CancellationToken ct = default)
    {
        return await _db.ClientTemporarySpeedSchedules
            .AsNoTracking()
            .Where(s => s.NetworkId == networkId && s.Status == ClientTemporarySpeedStatus.Active)
            .Select(s => new TemporarySpeedActiveItem
            {
                ClientId = s.ClientId,
                ScheduleId = s.Id,
                OriginalProfileId = s.OriginalProfileId,
                TemporaryProfileId = s.TemporaryProfileId,
                TemporaryProfileName = s.TemporaryProfile != null ? s.TemporaryProfile.Name : null,
                EndsAt = s.EndsAt
            })
            .ToListAsync(ct);
    }
}
