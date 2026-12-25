using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.CollectionPoint;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services.MikroTik;
using RadaTik.Services.Payments;

namespace RadaTik.Services.Clients;

public sealed class ClientMikroTikRenewalService(
    ApplicationDbContext context,
    IMikroTikPppoeUserService mikroTikUsers,
    ISmartPaySettingsService? smartPaySettings = null)
    : ApplicationServiceBase(context), IClientMikroTikRenewalService
{
    private readonly IMikroTikPppoeUserService _mikroTik = mikroTikUsers;

    private async Task<UnifiedSubscriptionEnd?> ResolveUnifiedEndAsync(int networkId, CancellationToken ct)
    {
        if (smartPaySettings == null)
        {
            return null;
        }

        SmartPayCompanyOptions options =
            await smartPaySettings.GetOptionsForNetworkAsync(networkId, ct);
        return options.EffectiveUnifiedEnd;
    }

    public async Task<BulkRenewClientsResult> BulkRenewOneMonthAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        CancellationToken ct = default)
    {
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

        // تسلسلي عمداً: DbContext غير آمن للتوازي داخل نفس النطاق.
        foreach (int clientId in distinctIds)
        {
            try
            {
                ClientOperationOutcome outcome = await RenewOneMonthAsync(clientId, networkId, ct);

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
            ? $"تم تجديد اشتراك {succeeded} من {distinctIds.Length} مشترك."
              + (failed > 0 ? $" فشل: {failed}." : "")
              + (notFound > 0 ? $" غير موجود: {notFound}." : "")
            : $"تعذر تجديد اشتراك المشتركين المحددين."
              + (failed > 0 ? $" فشل: {failed}." : "")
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

    public async Task<ClientOperationOutcome> RenewOneMonthAsync(int clientId, int networkId, CancellationToken ct = default)
    {
        Client? client = await ClientMikroTikLifecycleSupport.LoadClientAsync(Db, clientId, networkId, ct);
        if (client == null)
        {
            return ClientOperationOutcome.NotFoundClient();
        }

        try
        {
            DateTime now = AppClock.Now;
            UnifiedSubscriptionEnd? unifiedEnd = await ResolveUnifiedEndAsync(networkId, ct);
            DateTime newExpirationDate = SubscriptionRenewalMath.ResolveNewExpiration(
                client.AccountExpirationDate,
                now,
                months: 1,
                OverdueRenewalPolicy.OneMonthOnly,
                unifiedEnd);

            if (!string.IsNullOrWhiteSpace(client.UserName))
            {
                await RenewOnPresenceServersAsync(client, newExpirationDate, ct);
            }

            client.AccountExpirationDate = newExpirationDate;
            client.LastRenewalDate = AppClock.Now.Date;
            ClientMikroTikLifecycleSupport.MarkClientActiveAfterRenewal(client);
            client.LastUpdated = AppClock.Now;
            Db.Update(client);
            await Db.SaveChangesAsync(ct);

            return ClientOperationOutcome.Success(
                $"تم تجديد الاشتراك لمدة شهر حتى تاريخ {newExpirationDate:yyyy/MM/dd HH:mm}");
        }
        catch (Exception ex)
        {
            return ClientOperationOutcome.Fail(MikroTikErrorFormatter.Format("خطأ في تجديد الاشتراك", ex.Message));
        }
    }

    public async Task<ClientOperationOutcome> RenewSubscriptionAsync(
        int clientId,
        int networkId,
        DateTime? expirationDate,
        int? renewDays,
        CancellationToken ct = default)
    {
        Client? client = await ClientMikroTikLifecycleSupport.LoadClientAsync(Db, clientId, networkId, ct);
        if (client == null)
        {
            return ClientOperationOutcome.NotFoundClient();
        }

        DateTime newExpirationDate;
        if (renewDays.HasValue && renewDays.Value > 0)
        {
            newExpirationDate = AppClock.Now.AddDays(renewDays.Value);
        }
        else if (expirationDate.HasValue)
        {
            newExpirationDate = expirationDate.Value;
        }
        else
        {
            return ClientOperationOutcome.Fail("يجب تحديد تاريخ انتهاء الصلاحية أو عدد الأيام للتجديد");
        }

        if (string.IsNullOrEmpty(client.UserName))
        {
            return ClientOperationOutcome.Fail("لا يمكن التجديد: لم يتم تحديد اسم المستخدم");
        }

        try
        {
            await RenewOnPresenceServersAsync(client, newExpirationDate, ct);

            client.AccountExpirationDate = newExpirationDate;
            client.LastRenewalDate = AppClock.Now.Date;
            ClientMikroTikLifecycleSupport.MarkClientActiveAfterRenewal(client);
            client.LastUpdated = AppClock.Now;
            Db.Update(client);
            await Db.SaveChangesAsync(ct);

            return ClientOperationOutcome.Success(
                $"تم تجديد الاشتراك بنجاح حتى تاريخ {newExpirationDate:yyyy/MM/dd}");
        }
        catch (Exception ex)
        {
            return ClientOperationOutcome.Fail(MikroTikErrorFormatter.Format("خطأ في تجديد الاشتراك", ex.Message));
        }
    }

    public async Task<ClientOperationOutcome> RenewTo8thNextMonthAsync(int clientId, int networkId, CancellationToken ct = default)
    {
        Client? client = await ClientMikroTikLifecycleSupport.LoadClientAsync(Db, clientId, networkId, ct);
        if (client == null)
        {
            return ClientOperationOutcome.NotFoundClient();
        }

        if (string.IsNullOrEmpty(client.UserName))
        {
            return ClientOperationOutcome.Fail("لا يمكن التجديد: لم يتم تحديد اسم المستخدم");
        }

        try
        {
            DateTime today = AppClock.Now;
            UnifiedSubscriptionEnd schedule =
                await ResolveUnifiedEndAsync(networkId, ct)
                ?? new UnifiedSubscriptionEnd(8, 23, 59);
            DateTime renewalDate = SubscriptionRenewalMath.ResolveNextMonthUnifiedEnd(today, schedule);

            await RenewOnPresenceServersAsync(client, renewalDate, ct);

            client.AccountExpirationDate = renewalDate;
            client.LastRenewalDate = AppClock.Now.Date;
            ClientMikroTikLifecycleSupport.MarkClientActiveAfterRenewal(client);
            client.LastUpdated = AppClock.Now;
            Db.Update(client);
            await Db.SaveChangesAsync(ct);

            return ClientOperationOutcome.Success(
                $"تم تجديد الاشتراك بنجاح حتى {renewalDate:yyyy/MM/dd HH:mm} (يوم {schedule.DayOfMonth} الساعة {schedule.Hour:00}:{schedule.Minute:00} من الشهر القادم)");
        }
        catch (Exception ex)
        {
            return ClientOperationOutcome.Fail(MikroTikErrorFormatter.Format("خطأ في تجديد الاشتراك", ex.Message));
        }
    }

    public async Task<ClientOperationOutcome> QuickExtendAsync(
        int clientId,
        int networkId,
        int days,
        CancellationToken ct = default)
    {
        if (days <= 0)
        {
            return ClientOperationOutcome.Fail("عدد الأيام يجب أن يكون أكبر من صفر");
        }

        Client? client = await ClientMikroTikLifecycleSupport.LoadClientAsync(Db, clientId, networkId, ct);
        if (client == null)
        {
            return ClientOperationOutcome.NotFoundClient();
        }

        DateTime newExpirationDate = client.AccountExpirationDate.HasValue && client.AccountExpirationDate.Value > AppClock.Now
            ? client.AccountExpirationDate.Value.AddDays(days)
            : AppClock.Now.AddDays(days);

        if (!client.MikroTikServerId.HasValue || string.IsNullOrEmpty(client.UserName))
        {
            client.AccountExpirationDate = newExpirationDate;
            client.LastRenewalDate = AppClock.Now.Date;
            ClientMikroTikLifecycleSupport.MarkClientActiveAfterRenewal(client);
            client.LastUpdated = AppClock.Now;
            Db.Update(client);
            await Db.SaveChangesAsync(ct);
            return ClientOperationOutcome.Success(
                $"تم تمديد اشتراك {client.Name} لمدة {days} أيام حتى {newExpirationDate:yyyy/MM/dd}");
        }

        try
        {
            await RenewOnPresenceServersAsync(client, newExpirationDate, ct);

            client.AccountExpirationDate = newExpirationDate;
            client.LastRenewalDate = AppClock.Now.Date;
            ClientMikroTikLifecycleSupport.MarkClientActiveAfterRenewal(client);
            client.LastUpdated = AppClock.Now;
            Db.Update(client);
            await Db.SaveChangesAsync(ct);

            return ClientOperationOutcome.Success(
                $"تم تمديد اشتراك {client.Name} لمدة {days} أيام حتى {newExpirationDate:yyyy/MM/dd}");
        }
        catch (Exception ex)
        {
            return ClientOperationOutcome.Fail(MikroTikErrorFormatter.Format("خطأ في التمديد", ex.Message));
        }
    }

    public async Task<ClientRenewSubscriptionPageModel?> BuildRenewSubscriptionPageAsync(
        int clientId,
        int networkId,
        CancellationToken ct = default)
    {
        Client? client = await Db.Clients
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clientId && c.NetworkId == networkId, ct);
        if (client == null)
        {
            return null;
        }

        return new ClientRenewSubscriptionPageModel
        {
            ClientId = client.Id,
            ClientName = client.Name,
            CurrentExpirationDate = client.AccountExpirationDate
        };
    }

    public async Task RenewOnPresenceServersAsync(
        Client client,
        DateTime newExpirationDate,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(client.UserName))
        {
            return;
        }

        IReadOnlyList<int> serverIds = await ClientServerPresenceHelper.GetPppoeServerIdsAsync(
            Db,
            client.Id,
            client.MikroTikServerId,
            client.ActiveServingServerId,
            ct);

        if (serverIds.Count == 0)
        {
            if (client.MikroTikServerId is > 0 || client.ActiveServingServerId is > 0)
            {
                throw new InvalidOperationException(
                    "تعذر تحديد سيرفر MikroTik لتفعيل الحساب بعد التجديد.");
            }

            return;
        }

        int criticalServerId = client.ActiveServingServerId is int active && active > 0
            ? active
            : client.MikroTikServerId is int home && home > 0
                ? home
                : serverIds[0];

        List<string> errors = [];
        HashSet<int> failedServerIds = [];
        foreach (int serverId in serverIds)
        {
            try
            {
                await _mikroTik.RenewPPPoESubscription(client.UserName, serverId, newExpirationDate);
            }
            catch (Exception ex)
            {
                failedServerIds.Add(serverId);
                errors.Add($"سيرفر {serverId}: {ex.Message}");
            }
        }

        if (failedServerIds.Contains(criticalServerId) || errors.Count == serverIds.Count)
        {
            throw new InvalidOperationException(
                "فشل تفعيل الحساب على MikroTik بعد التجديد. "
                + string.Join("؛ ", errors.Take(3)));
        }
    }
}
