using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

public sealed class RecurringSpeedScheduleService : IRecurringSpeedScheduleService
{
    private static readonly string[] ArabicDays =
    {
        "أحد", "إثنين", "ثلاثاء", "أربعاء", "خميس", "جمعة", "سبت"
    };

    private readonly ApplicationDbContext _db;
    private readonly IClientMikroTikLifecycleService _lifecycle;
    private readonly ILogger<RecurringSpeedScheduleService> _logger;

    public RecurringSpeedScheduleService(
        ApplicationDbContext db,
        IClientMikroTikLifecycleService lifecycle,
        ILogger<RecurringSpeedScheduleService> logger)
    {
        _db = db;
        _lifecycle = lifecycle;
        _logger = logger;
    }

    public async Task<RecurringSpeedScheduleResult> ScheduleAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        int scheduledProfileId,
        int daysOfWeekMask,
        TimeSpan windowStart,
        TimeSpan windowEnd,
        DateTime validFrom,
        DateTime validTo,
        string? createdByUserId,
        string? notes,
        bool replaceExisting = true,
        CancellationToken ct = default)
    {
        int[] ids = (clientIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return RecurringSpeedScheduleResult.Fail("لم يتم تحديد أي مشترك.");
        }

        if (scheduledProfileId <= 0)
        {
            return RecurringSpeedScheduleResult.Fail("الرجاء اختيار بروفايل مجدول صالح.");
        }

        if (daysOfWeekMask <= 0 || daysOfWeekMask > 127)
        {
            return RecurringSpeedScheduleResult.Fail("اختر يوماً واحداً على الأقل من أيام الأسبوع.");
        }

        DateTime now = AppClock.Now;
        DateTime fromDate = validFrom.Date;
        DateTime toDate = validTo.Date;
        if (toDate < fromDate)
        {
            return RecurringSpeedScheduleResult.Fail("تاريخ نهاية الصلاحية يجب أن يكون بعد البداية.");
        }

        if (toDate < now.Date)
        {
            return RecurringSpeedScheduleResult.Fail("فترة الصلاحية منتهية مسبقاً.");
        }

        List<Client> clients = await _db.Clients
            .Where(c => c.NetworkId == networkId && ids.Contains(c.Id))
            .ToListAsync(ct);

        if (clients.Count == 0)
        {
            return RecurringSpeedScheduleResult.Fail("لا يوجد مشتركين ضمن الشبكة الحالية.");
        }

        bool tempActive = await _db.ClientTemporarySpeedSchedules.AnyAsync(
            s => s.NetworkId == networkId
                 && s.Status == ClientTemporarySpeedStatus.Active
                 && ids.Contains(s.ClientId),
            ct);
        if (tempActive)
        {
            return RecurringSpeedScheduleResult.Fail(
                "بعض المحددين لديهم سرعة مؤقتة نشطة. ألغِها أولاً قبل الجدولة الدورية.");
        }

        List<ClientRecurringSpeedSchedule> active = await _db.ClientRecurringSpeedSchedules
            .Where(s => s.NetworkId == networkId
                        && s.Status == ClientRecurringSpeedStatus.Active
                        && ids.Contains(s.ClientId))
            .ToListAsync(ct);

        if (active.Count > 0 && !replaceExisting)
        {
            return RecurringSpeedScheduleResult.Fail(
                "بعض المحددين لديهم جدولة سرعة دورية نشطة. ألغِها أولاً أو فعّل الاستبدال.");
        }

        Dictionary<int, int> originalByClient = active
            .GroupBy(s => s.ClientId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(x => x.Id).First().OriginalProfileId);

        foreach (ClientRecurringSpeedSchedule old in active)
        {
            if (old.IsCurrentlyApplied)
            {
                BulkChangeProfileResult revert = await _lifecycle.BulkChangeProfileAsync(
                    networkId,
                    new[] { old.ClientId },
                    old.OriginalProfileId,
                    perClientServerIds: null,
                    ct);
                if (!revert.Success)
                {
                    return RecurringSpeedScheduleResult.Fail(
                        "تعذر استعادة السرعة قبل استبدال الجدولة: " + revert.Message,
                        revert.Errors);
                }
            }

            old.Status = ClientRecurringSpeedStatus.Cancelled;
            old.IsCurrentlyApplied = false;
            old.CompletedAt = now;
            old.Notes = string.IsNullOrWhiteSpace(old.Notes)
                ? "أُلغي لاستبداله بجدولة جديدة"
                : old.Notes + " | أُلغي لاستبداله بجدولة جديدة";
        }

        List<ClientRecurringSpeedSchedule> created = new();
        foreach (Client client in clients)
        {
            int originalId = originalByClient.TryGetValue(client.Id, out int kept)
                ? kept
                : client.ProfileId;

            if (originalId <= 0)
            {
                return RecurringSpeedScheduleResult.Fail(
                    $"المشترك «{client.Name}» بلا بروفايل أصلي صالح.");
            }

            if (scheduledProfileId == originalId)
            {
                return RecurringSpeedScheduleResult.Fail(
                    $"البروفايل المجدول مطابق للسرعة الحالية للمشترك «{client.Name}».");
            }

            created.Add(new ClientRecurringSpeedSchedule
            {
                ClientId = client.Id,
                NetworkId = networkId,
                OriginalProfileId = originalId,
                ScheduledProfileId = scheduledProfileId,
                DaysOfWeekMask = daysOfWeekMask,
                WindowStart = windowStart,
                WindowEnd = windowEnd,
                ValidFrom = fromDate,
                ValidTo = toDate,
                Status = ClientRecurringSpeedStatus.Active,
                IsCurrentlyApplied = false,
                CreatedByUserId = createdByUserId,
                Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
                CreatedAt = now
            });
        }

        _db.ClientRecurringSpeedSchedules.AddRange(created);
        await _db.SaveChangesAsync(ct);

        // طبّق فوراً إن كنا داخل النافذة الآن.
        int appliedNow = 0;
        foreach (ClientRecurringSpeedSchedule row in created.Where(r => r.IsInsideWindow(now)))
        {
            BulkChangeProfileResult apply = await _lifecycle.BulkChangeProfileAsync(
                networkId,
                new[] { row.ClientId },
                scheduledProfileId,
                perClientServerIds: null,
                ct);
            if (apply.Success)
            {
                row.IsCurrentlyApplied = true;
                row.LastAppliedAt = AppClock.Now;
                row.LastError = null;
                appliedNow++;
            }
            else
            {
                row.LastError = apply.Message;
                _logger.LogWarning(
                    "Recurring speed immediate apply failed for client {ClientId}: {Message}",
                    row.ClientId,
                    apply.Message);
            }
        }

        if (appliedNow > 0)
        {
            await _db.SaveChangesAsync(ct);
        }

        string daysText = FormatDays(daysOfWeekMask);
        string windowText = FormatWindow(windowStart, windowEnd);
        return RecurringSpeedScheduleResult.Ok(
            $"تم جدولة سرعة دورية لـ {created.Count} مشترك ({daysText} · {windowText} · حتى {toDate:yyyy/MM/dd}).",
            scheduled: created.Count,
            applied: appliedNow);
    }

    public async Task<RecurringSpeedScheduleResult> CancelAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        bool revertIfApplied = true,
        CancellationToken ct = default)
    {
        int[] ids = (clientIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return RecurringSpeedScheduleResult.Fail("لم يتم تحديد أي مشترك.");
        }

        List<ClientRecurringSpeedSchedule> active = await _db.ClientRecurringSpeedSchedules
            .Where(s => s.NetworkId == networkId
                        && s.Status == ClientRecurringSpeedStatus.Active
                        && ids.Contains(s.ClientId))
            .ToListAsync(ct);

        if (active.Count == 0)
        {
            return RecurringSpeedScheduleResult.Fail("لا توجد جدولة سرعة دورية نشطة للمحددين.");
        }

        int cancelled = 0;
        int reverted = 0;
        List<string> errors = new();
        DateTime now = AppClock.Now;

        foreach (ClientRecurringSpeedSchedule row in active)
        {
            if (revertIfApplied && row.IsCurrentlyApplied)
            {
                BulkChangeProfileResult result = await _lifecycle.BulkChangeProfileAsync(
                    networkId,
                    new[] { row.ClientId },
                    row.OriginalProfileId,
                    perClientServerIds: null,
                    ct);
                if (result.Success)
                {
                    row.IsCurrentlyApplied = false;
                    row.LastRevertedAt = now;
                    reverted++;
                }
                else
                {
                    row.Status = ClientRecurringSpeedStatus.Failed;
                    row.CompletedAt = now;
                    row.LastError = result.Message;
                    errors.Add($"#{row.ClientId}: {result.Message}");
                    continue;
                }
            }

            row.Status = ClientRecurringSpeedStatus.Cancelled;
            row.CompletedAt = now;
            cancelled++;
        }

        await _db.SaveChangesAsync(ct);

        if (cancelled == 0)
        {
            return RecurringSpeedScheduleResult.Fail("تعذر إلغاء الجدولة الدورية.", errors);
        }

        return RecurringSpeedScheduleResult.Ok(
            $"تم إلغاء الجدولة الدورية لـ {cancelled} مشترك.",
            cancelled: cancelled,
            reverted: reverted);
    }

    public async Task CancelActiveForClientsAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        string? reason,
        int? keepIfScheduledProfileId = null,
        CancellationToken ct = default)
    {
        int[] ids = (clientIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        IQueryable<ClientRecurringSpeedSchedule> query = _db.ClientRecurringSpeedSchedules
            .Where(s => s.NetworkId == networkId
                        && s.Status == ClientRecurringSpeedStatus.Active
                        && ids.Contains(s.ClientId));

        if (keepIfScheduledProfileId is int keepId && keepId > 0)
        {
            query = query.Where(s => s.ScheduledProfileId != keepId);
        }

        List<ClientRecurringSpeedSchedule> active = await query.ToListAsync(ct);
        if (active.Count == 0)
        {
            return;
        }

        DateTime now = AppClock.Now;
        string note = string.IsNullOrWhiteSpace(reason)
            ? "أُلغي بسبب تغيير بروفايل يدوي"
            : reason.Trim();

        foreach (ClientRecurringSpeedSchedule row in active)
        {
            row.Status = ClientRecurringSpeedStatus.Cancelled;
            row.IsCurrentlyApplied = false;
            row.CompletedAt = now;
            row.Notes = string.IsNullOrWhiteSpace(row.Notes) ? note : row.Notes + " | " + note;
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<(int Applied, int Reverted, int Completed)> ProcessTickAsync(CancellationToken ct = default)
    {
        DateTime now = AppClock.Now;
        int applied = 0;
        int reverted = 0;
        int completed = 0;

        List<ClientRecurringSpeedSchedule> active = await _db.ClientRecurringSpeedSchedules
            .Where(s => s.Status == ClientRecurringSpeedStatus.Active)
            .OrderBy(s => s.Id)
            .Take(400)
            .ToListAsync(ct);

        if (active.Count == 0)
        {
            return (0, 0, 0);
        }

        foreach (ClientRecurringSpeedSchedule row in active)
        {
            try
            {
                if (now.Date > row.ValidTo.Date)
                {
                    if (row.IsCurrentlyApplied)
                    {
                        BulkChangeProfileResult revert = await _lifecycle.BulkChangeProfileAsync(
                            row.NetworkId,
                            new[] { row.ClientId },
                            row.OriginalProfileId,
                            perClientServerIds: null,
                            ct);
                        if (revert.Success)
                        {
                            row.IsCurrentlyApplied = false;
                            row.LastRevertedAt = now;
                            reverted++;
                        }
                        else
                        {
                            row.Status = ClientRecurringSpeedStatus.Failed;
                            row.CompletedAt = now;
                            row.LastError = revert.Message;
                            continue;
                        }
                    }

                    row.Status = ClientRecurringSpeedStatus.Completed;
                    row.CompletedAt = now;
                    completed++;
                    continue;
                }

                if (now.Date < row.ValidFrom.Date)
                {
                    continue;
                }

                bool inside = row.IsInsideWindow(now);
                if (inside && !row.IsCurrentlyApplied)
                {
                    // لا تطبّق فوق سرعة مؤقتة نشطة.
                    bool tempBusy = await _db.ClientTemporarySpeedSchedules.AnyAsync(
                        t => t.ClientId == row.ClientId
                             && t.Status == ClientTemporarySpeedStatus.Active,
                        ct);
                    if (tempBusy)
                    {
                        continue;
                    }

                    BulkChangeProfileResult apply = await _lifecycle.BulkChangeProfileAsync(
                        row.NetworkId,
                        new[] { row.ClientId },
                        row.ScheduledProfileId,
                        perClientServerIds: null,
                        ct);
                    if (apply.Success)
                    {
                        row.IsCurrentlyApplied = true;
                        row.LastAppliedAt = now;
                        row.LastError = null;
                        applied++;
                    }
                    else
                    {
                        row.LastError = apply.Message;
                    }
                }
                else if (!inside && row.IsCurrentlyApplied)
                {
                    BulkChangeProfileResult revert = await _lifecycle.BulkChangeProfileAsync(
                        row.NetworkId,
                        new[] { row.ClientId },
                        row.OriginalProfileId,
                        perClientServerIds: null,
                        ct);
                    if (revert.Success)
                    {
                        row.IsCurrentlyApplied = false;
                        row.LastRevertedAt = now;
                        row.LastError = null;
                        reverted++;
                    }
                    else
                    {
                        row.LastError = revert.Message;
                    }
                }
            }
            catch (Exception ex)
            {
                row.LastError = ex.Message;
                _logger.LogError(ex, "Recurring speed tick failed for schedule {ScheduleId}", row.Id);
            }
        }

        await _db.SaveChangesAsync(ct);
        return (applied, reverted, completed);
    }

    public async Task<IReadOnlyList<RecurringSpeedActiveItem>> GetActiveForNetworkAsync(
        int networkId,
        CancellationToken ct = default)
    {
        List<ClientRecurringSpeedSchedule> rows = await _db.ClientRecurringSpeedSchedules
            .AsNoTracking()
            .Include(s => s.ScheduledProfile)
            .Where(s => s.NetworkId == networkId && s.Status == ClientRecurringSpeedStatus.Active)
            .OrderBy(s => s.ClientId)
            .ToListAsync(ct);

        return rows.Select(s => new RecurringSpeedActiveItem
        {
            ClientId = s.ClientId,
            ScheduleId = s.Id,
            ScheduledProfileId = s.ScheduledProfileId,
            ScheduledProfileName = s.ScheduledProfile?.Name,
            DaysOfWeekMask = s.DaysOfWeekMask,
            WindowStart = s.WindowStart,
            WindowEnd = s.WindowEnd,
            ValidFrom = s.ValidFrom,
            ValidTo = s.ValidTo,
            IsCurrentlyApplied = s.IsCurrentlyApplied,
            WindowDisplay = FormatWindow(s.WindowStart, s.WindowEnd),
            DaysDisplay = FormatDays(s.DaysOfWeekMask)
        }).ToList();
    }

    private static string FormatWindow(TimeSpan start, TimeSpan end) =>
        $"{start:hh\\:mm}–{end:hh\\:mm}";

    private static string FormatDays(int mask)
    {
        List<string> names = new();
        for (int i = 0; i < 7; i++)
        {
            if ((mask & (1 << i)) != 0)
            {
                names.Add(ArabicDays[i]);
            }
        }

        return names.Count == 0 ? "—" : string.Join("، ", names);
    }
}
