using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.MikroTik;

namespace RadaTik.Services.Clients;

public sealed partial class ClientMikroTikLifecycleService(
    ApplicationDbContext context,
    IMikroTikPppoeUserService mikroTikUsers,
    IClientMikroTikRenewalService renewal,
    IClientMikroTikExpirationService expiration)
    : ApplicationServiceBase(context), IClientMikroTikLifecycleService
{
    private readonly IMikroTikPppoeUserService _mikroTik = mikroTikUsers;
    private readonly IClientMikroTikRenewalService _renewal = renewal;
    private readonly IClientMikroTikExpirationService _expiration = expiration;

    public async Task<ClientOperationOutcome> ToggleActiveAsync(int clientId, int networkId, CancellationToken ct = default)
    {
        Client? client = await Db.Clients
            .FirstOrDefaultAsync(c => c.Id == clientId && c.NetworkId == networkId, ct);
        if (client == null)
        {
            return ClientOperationOutcome.NotFoundClient();
        }

        client.IsActive = !client.IsActive;
        client.LastUpdated = AppClock.Now;
        Db.Update(client);
        await Db.SaveChangesAsync(ct);

        string status = client.IsActive ? "مفعل" : "معطل";
        return ClientOperationOutcome.Success($"تم {status} العميل بنجاح");
    }

    public async Task<ClientOperationOutcome> FreezeAsync(
        int clientId,
        int networkId,
        IReadOnlyList<int>? targetServerIds = null,
        CancellationToken ct = default)
    {
        Client? client = await LoadClientAsync(clientId, networkId, ct);
        if (client == null)
        {
            return ClientOperationOutcome.NotFoundClient();
        }

        if (string.IsNullOrEmpty(client.UserName))
        {
            return ClientOperationOutcome.Fail("لا يمكن تجميد الحساب: لم يتم تحديد اسم المستخدم");
        }

        try
        {
            int applied = await FreezeOnPresenceServersAsync(client, freeze: true, targetServerIds, ct);
            return ClientOperationOutcome.Success(
                applied <= 1
                    ? "تم تجميد الإنترنت للمشترك على السيرفر المحدد"
                    : $"تم تجميد الإنترنت للمشترك على {applied} سيرفرات");
        }
        catch (Exception ex)
        {
            return ClientOperationOutcome.Fail(MikroTikErrorFormatter.Format("خطأ في تجميد الحساب", ex.Message));
        }
    }

    public async Task<ClientOperationOutcome> UnfreezeAsync(
        int clientId,
        int networkId,
        IReadOnlyList<int>? targetServerIds = null,
        CancellationToken ct = default)
    {
        Client? client = await LoadClientAsync(clientId, networkId, ct);
        if (client == null)
        {
            return ClientOperationOutcome.NotFoundClient();
        }

        if (string.IsNullOrEmpty(client.UserName))
        {
            return ClientOperationOutcome.Fail("لا يمكن تفعيل الحساب: لم يتم تحديد اسم المستخدم");
        }

        try
        {
            int applied = await FreezeOnPresenceServersAsync(client, freeze: false, targetServerIds, ct);

            // تفعيل الإنترنت على MikroTik مع اشتراك ساري يجب أن يعيد الحالة الإدارية «مفعل»
            // وإلا يظهر تناقض: متصل (أخضر) ومعطّل (أحمر).
            ClientMikroTikLifecycleSupport.MarkClientActiveAfterRenewal(client);
            client.LastUpdated = AppClock.Now;
            Db.Update(client);
            await Db.SaveChangesAsync(ct);

            return ClientOperationOutcome.Success(
                applied <= 1
                    ? "تم تفعيل الحساب على السيرفر المحدد"
                    : $"تم تفعيل الحساب على {applied} سيرفرات");
        }
        catch (Exception ex)
        {
            return ClientOperationOutcome.Fail(MikroTikErrorFormatter.Format("خطأ في تفعيل الحساب", ex.Message));
        }
    }

    public async Task<BulkFreezeClientsResult> BulkFreezeOrUnfreezeAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        bool freeze,
        IReadOnlyList<int>? targetServerIds = null,
        IReadOnlyDictionary<int, IReadOnlyList<int>>? perClientServerIds = null,
        CancellationToken ct = default)
    {
        if (clientIds == null || clientIds.Count == 0)
        {
            return BulkFreezeClientsResult.Fail("لم يتم تحديد أي مشترك.");
        }

        int[] distinctIds = clientIds.Where(id => id > 0).Distinct().Take(25).ToArray();
        if (distinctIds.Length == 0)
        {
            return BulkFreezeClientsResult.Fail("لم يتم تحديد أي مشترك صالح.");
        }

        string actionAr = freeze ? "تجميد" : "تفعيل";
        int succeeded = 0;
        int failed = 0;
        int notFound = 0;
        List<string> errors = new(Math.Min(distinctIds.Length, 40));

        // تسلسلي عمداً: DbContext غير آمن للتوازي داخل نفس النطاق.
        foreach (int clientId in distinctIds)
        {
            try
            {
                IReadOnlyList<int>? serversForClient = null;
                if (perClientServerIds != null
                    && perClientServerIds.TryGetValue(clientId, out IReadOnlyList<int>? mapped)
                    && mapped is { Count: > 0 })
                {
                    serversForClient = mapped;
                }
                else if (targetServerIds is { Count: > 0 })
                {
                    serversForClient = targetServerIds;
                }

                ClientOperationOutcome outcome = freeze
                    ? await FreezeAsync(clientId, networkId, serversForClient, ct)
                    : await UnfreezeAsync(clientId, networkId, serversForClient, ct);

                if (outcome.NotFound)
                {
                    notFound++;
                    continue;
                }

                if (outcome.IsSuccess)
                {
                    succeeded++;
                    continue;
                }

                failed++;
                if (errors.Count < 30)
                {
                    errors.Add($"#{clientId}: {outcome.ErrorMessage ?? "فشل"}");
                }
            }
            catch (Exception ex)
            {
                failed++;
                if (errors.Count < 30)
                {
                    errors.Add($"#{clientId}: {ex.Message}");
                }
            }
        }

        bool ok = succeeded > 0;
        string message = ok
            ? $"تم {actionAr} {succeeded} من {distinctIds.Length} مشترك."
              + (failed > 0 ? $" فشل: {failed}." : "")
              + (notFound > 0 ? $" غير موجود: {notFound}." : "")
            : $"تعذر {actionAr} المشتركين المحددين."
              + (failed > 0 ? $" فشل: {failed}." : "")
              + (notFound > 0 ? $" غير موجود: {notFound}." : "");

        return ok
            ? BulkFreezeClientsResult.Ok(message, distinctIds.Length, succeeded, failed, notFound, errors)
            : new BulkFreezeClientsResult
            {
                Success = false,
                Message = message,
                RequestedCount = distinctIds.Length,
                SucceededCount = succeeded,
                FailedCount = failed,
                NotFoundCount = notFound,
                Errors = errors,
            };
    }

    public Task<BulkRenewClientsResult> BulkRenewOneMonthAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        CancellationToken ct = default) =>
        _renewal.BulkRenewOneMonthAsync(networkId, clientIds, ct);

    public Task<ClientOperationOutcome> RenewOneMonthAsync(int clientId, int networkId, CancellationToken ct = default) =>
        _renewal.RenewOneMonthAsync(clientId, networkId, ct);

    public Task<ClientOperationOutcome> RenewSubscriptionAsync(
        int clientId,
        int networkId,
        DateTime? expirationDate,
        int? renewDays,
        CancellationToken ct = default) =>
        _renewal.RenewSubscriptionAsync(clientId, networkId, expirationDate, renewDays, ct);

    public Task<ClientOperationOutcome> RenewTo8thNextMonthAsync(int clientId, int networkId, CancellationToken ct = default) =>
        _renewal.RenewTo8thNextMonthAsync(clientId, networkId, ct);

    public Task<ClientOperationOutcome> QuickExtendAsync(
        int clientId,
        int networkId,
        int days,
        CancellationToken ct = default) =>
        _renewal.QuickExtendAsync(clientId, networkId, days, ct);

    public async Task<ClientOperationOutcome> ActivateAndCourtesyExtendAsync(
        int clientId,
        int networkId,
        int days,
        CancellationToken ct = default)
    {
        if (days is not (3 or 5))
        {
            return ClientOperationOutcome.Fail("التمديد المجاملاتي مسموح لـ 3 أو 5 أيام فقط.");
        }

        Client? client = await LoadClientAsync(clientId, networkId, ct);
        if (client == null)
        {
            return ClientOperationOutcome.NotFoundClient();
        }

        DateTime now = AppClock.Now;
        if (client.LastCourtesyExtensionAt is DateTime last
            && last.Year == now.Year
            && last.Month == now.Month)
        {
            return ClientOperationOutcome.Fail(
                $"تم استخدام التمديد المجاملاتي لهذا المشترك مسبقاً في {last:yyyy/MM} — مرة واحدة فقط في الشهر.");
        }

        // تفعيل مؤقت فقط: لا نغيّر تاريخ انتهاء الاشتراك ولا LastRenewalDate (حتى لا يظهر «مجدّد» لنقطة التحصيل).
        DateTime temporaryAccessUntil = now.AddDays(days);
        if (client.AccountExpirationDate is DateTime subscriptionEnd && subscriptionEnd > temporaryAccessUntil)
        {
            // لا نقصّر صلاحية MikroTik إن كان الاشتراك ما زال سارياً بعد نافذة التفعيل المؤقت.
            temporaryAccessUntil = subscriptionEnd;
        }

        DateTime? preservedExpiration = client.AccountExpirationDate;
        DateTime? preservedLastRenewal = client.LastRenewalDate;

        try
        {
            if (!string.IsNullOrWhiteSpace(client.UserName))
            {
                try
                {
                    await FreezeOnPresenceServersAsync(client, freeze: false, targetServerIds: null, ct);
                }
                catch
                {
                    // إن فشل التفعيل على MikroTik نكمل التفعيل محلياً ثم نزامن انتهاء الوصول المؤقت.
                }

                await _renewal.RenewOnPresenceServersAsync(client, temporaryAccessUntil, ct);
            }

            client.AccountExpirationDate = preservedExpiration;
            client.LastRenewalDate = preservedLastRenewal;
            client.LastCourtesyExtensionAt = now;
            client.IsActive = true;
            client.ConnectionStatus = "مفعل";
            client.LastUpdated = now;
            Db.Update(client);
            await Db.SaveChangesAsync(ct);

            string subEndText = preservedExpiration?.ToString("yyyy/MM/dd") ?? "غير محدد";
            return ClientOperationOutcome.Success(
                $"تم تفعيل «{client.Name}» لمدة {days} أيام (حتى {temporaryAccessUntil:yyyy/MM/dd}) دون تغيير تاريخ انتهاء الاشتراك ({subEndText}).");
        }
        catch (Exception ex)
        {
            return ClientOperationOutcome.Fail(MikroTikErrorFormatter.Format("خطأ في التفعيل والتمديد", ex.Message));
        }
    }

    public async Task<BulkFreezeClientsResult> BulkSetVipAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        bool isVip,
        string? note,
        ClientVipBenefitKind? benefitKind,
        decimal? discountPercent,
        bool applyBenefits,
        CancellationToken ct = default)
    {
        if (clientIds == null || clientIds.Count == 0)
        {
            return BulkFreezeClientsResult.Fail("لم يتم تحديد أي مشترك.");
        }

        int[] distinctIds = clientIds.Where(id => id > 0).Distinct().Take(80).ToArray();
        if (distinctIds.Length == 0)
        {
            return BulkFreezeClientsResult.Fail("لم يتم تحديد أي مشترك صالح.");
        }

        List<Client> clients = await Db.Clients
            .Where(c => c.NetworkId == networkId && distinctIds.Contains(c.Id))
            .ToListAsync(ct);

        HashSet<int> found = clients.Select(c => c.Id).ToHashSet();
        int notFound = distinctIds.Count(id => !found.Contains(id));
        DateTime now = AppClock.Now;
        int succeeded = 0;
        int failed = 0;
        List<string> errors = new();

        foreach (Client client in clients)
        {
            try
            {
                ClientVipBenefitKind? kind = applyBenefits ? benefitKind : null;
                decimal? percent = applyBenefits ? discountPercent : null;
                ClientVipAssignment.Apply(client, isVip, note, now, kind, percent);
                client.LastUpdated = now;
                succeeded++;
            }
            catch (Exception ex)
            {
                failed++;
                if (errors.Count < 20)
                {
                    errors.Add($"#{client.Id}: {ex.Message}");
                }
            }
        }

        if (succeeded > 0)
        {
            await Db.SaveChangesAsync(ct);
        }

        string verb = isVip ? "تعيين VIP" : "إلغاء VIP";
        string message = failed == 0 && notFound == 0
            ? $"تم {verb} لـ {succeeded} مشترك."
            : $"اكتمل {verb}: نجح {succeeded}، فشل {failed}، غير موجود {notFound}.";

        return failed == 0 && notFound == 0
            ? BulkFreezeClientsResult.Ok(message, distinctIds.Length, succeeded, failed, notFound, errors)
            : new BulkFreezeClientsResult
            {
                Success = succeeded > 0,
                Message = message,
                RequestedCount = distinctIds.Length,
                SucceededCount = succeeded,
                FailedCount = failed,
                NotFoundCount = notFound,
                Errors = errors
            };
    }

    public async Task<BulkRenewClientsResult> BulkActivateAndCourtesyExtendAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        int days,
        CancellationToken ct = default)
    {
        if (days is not (3 or 5))
        {
            return BulkRenewClientsResult.Fail("التمديد المجاملاتي مسموح لـ 3 أو 5 أيام فقط.");
        }

        if (clientIds == null || clientIds.Count == 0)
        {
            return BulkRenewClientsResult.Fail("لم يتم تحديد أي مشترك.");
        }

        int[] distinctIds = clientIds.Where(id => id > 0).Distinct().Take(25).ToArray();
        if (distinctIds.Length == 0)
        {
            return BulkRenewClientsResult.Fail("لم يتم تحديد أي مشترك صالح.");
        }

        int succeeded = 0;
        int failed = 0;
        int notFound = 0;
        List<string> errors = new(Math.Min(distinctIds.Length, 40));

        foreach (int clientId in distinctIds)
        {
            try
            {
                ClientOperationOutcome outcome = await ActivateAndCourtesyExtendAsync(
                    clientId, networkId, days, ct);

                if (outcome.NotFound)
                {
                    notFound++;
                    continue;
                }

                if (outcome.IsSuccess)
                {
                    succeeded++;
                    continue;
                }

                failed++;
                if (errors.Count < 30)
                {
                    errors.Add($"#{clientId}: {outcome.ErrorMessage ?? "فشل"}");
                }
            }
            catch (Exception ex)
            {
                failed++;
                if (errors.Count < 30)
                {
                    errors.Add($"#{clientId}: {ex.Message}");
                }
            }
        }

        bool ok = succeeded > 0;
        string message = ok
            ? $"تم تفعيل وتمديد {succeeded} من {distinctIds.Length} مشترك بمقدار {days} أيام."
              + (failed > 0 ? $" فشل/مرفوض: {failed}." : "")
              + (notFound > 0 ? $" غير موجود: {notFound}." : "")
            : $"تعذر تفعيل وتمديد المشتركين المحددين ({days} أيام)."
              + (failed > 0 ? $" فشل/مرفوض: {failed}." : "")
              + (notFound > 0 ? $" غير موجود: {notFound}." : "");

        return ok
            ? BulkRenewClientsResult.Ok(message, distinctIds.Length, succeeded, failed, notFound, errors)
            : new BulkRenewClientsResult
            {
                Success = false,
                Message = message,
                RequestedCount = distinctIds.Length,
                SucceededCount = succeeded,
                FailedCount = failed,
                NotFoundCount = notFound,
                Errors = errors,
            };
    }

    public Task<ClientRenewSubscriptionPageModel?> BuildRenewSubscriptionPageAsync(
        int clientId,
        int networkId,
        CancellationToken ct = default) =>
        _renewal.BuildRenewSubscriptionPageAsync(clientId, networkId, ct);

    public async Task<ClientOperationOutcome> SyncWithMikroTikAsync(int clientId, int networkId, CancellationToken ct = default)
    {
        Client? client = await LoadClientAsync(clientId, networkId, ct);
        if (client == null)
        {
            return ClientOperationOutcome.NotFoundClient();
        }

        return await SyncClientToMikroTikCoreAsync(client);
    }

    public async Task<BulkFreezeClientsResult> BulkSyncWithMikroTikAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        CancellationToken ct = default)
    {
        if (clientIds == null || clientIds.Count == 0)
        {
            return BulkFreezeClientsResult.Fail("لم يتم تحديد أي مشترك.");
        }

        int[] distinctIds = clientIds.Where(id => id > 0).Distinct().Take(60).ToArray();
        if (distinctIds.Length == 0)
        {
            return BulkFreezeClientsResult.Fail("لم يتم تحديد أي مشترك صالح.");
        }

        List<Client> clients = await Db.Clients
            .Where(c => c.NetworkId == networkId && distinctIds.Contains(c.Id))
            .Include(c => c.MikroTikServer)
            .ToListAsync(ct);

        HashSet<int> profileIds = clients
            .Where(c => c.ProfileId > 0)
            .Select(c => c.ProfileId)
            .Distinct()
            .ToHashSet();
        Dictionary<int, Profile> profiles = profileIds.Count == 0
            ? new Dictionary<int, Profile>()
            : await Db.Profiles.AsNoTracking()
                .Where(p => profileIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, ct);

        HashSet<int> found = clients.Select(c => c.Id).ToHashSet();
        int notFound = distinctIds.Count(id => !found.Contains(id));
        int succeeded = 0;
        int failed = 0;
        List<string> errors = new();

        foreach (Client client in clients)
        {
            ct.ThrowIfCancellationRequested();
            if (profiles.TryGetValue(client.ProfileId, out Profile? profile))
            {
                client.Profile = profile;
            }

            ClientOperationOutcome outcome = await SyncClientToMikroTikCoreAsync(client);
            if (outcome.IsSuccess)
            {
                succeeded++;
            }
            else
            {
                failed++;
                if (errors.Count < 25)
                {
                    string who = string.IsNullOrWhiteSpace(client.Name) ? $"#{client.Id}" : client.Name;
                    errors.Add($"{who}: {outcome.ErrorMessage ?? "فشل المزامنة"}");
                }
            }
        }

        string message = failed == 0 && notFound == 0
            ? $"تمت مزامنة {succeeded} مشتركاً من قاعدة البيانات إلى MikroTik."
            : $"اكتملت المزامنة: نجح {succeeded}، فشل {failed}، غير موجود {notFound}.";

        return failed == 0 && notFound == 0
            ? BulkFreezeClientsResult.Ok(message, distinctIds.Length, succeeded, failed, notFound, errors)
            : new BulkFreezeClientsResult
            {
                Success = succeeded > 0,
                Message = message,
                RequestedCount = distinctIds.Length,
                SucceededCount = succeeded,
                FailedCount = failed,
                NotFoundCount = notFound,
                Errors = errors
            };
    }

}
