using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.CollectionPoint;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Approvals;
using RadaTik.Services.MikroTik;
using RadaTik.Services.Payments;
using RadaTik.Services.PriceOffers;

namespace RadaTik.Services.Clients;

public sealed partial class ClientProvisioningService(
    ApplicationDbContext context,
    IMikroTikPppoeUserService mikroTikUsers,
    UserManager<ApplicationUser> userManager,
    IUsageBasedSubscriptionChargeService usageChargeService,
    IEmployeeServiceApprovalRequestService approvalRequests,
    IErpCustomerLinkService erpCustomers,
    ICompanyPriceOfferService priceOffers,
    IClientPhoneDuplicateService phoneDuplicates,
    ISmartPaySettingsService smartPaySettings,
    ILogger<ClientProvisioningService> logger)
    : ApplicationServiceBase(context), IClientProvisioningService
{
    private readonly IMikroTikPppoeUserService _mikroTik = mikroTikUsers;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IUsageBasedSubscriptionChargeService _usageChargeService = usageChargeService;
    private readonly IEmployeeServiceApprovalRequestService _approvalRequests = approvalRequests;
    private readonly IErpCustomerLinkService _erpCustomers = erpCustomers;
    private readonly ICompanyPriceOfferService _priceOffers = priceOffers;
    private readonly IClientPhoneDuplicateService _phoneDuplicates = phoneDuplicates;
    private readonly ISmartPaySettingsService _smartPaySettings = smartPaySettings;
    private readonly ILogger<ClientProvisioningService> _logger = logger;

    private async Task ApplyDefaultOrUnifiedExpirationAsync(Client client, int networkId, CancellationToken ct)
    {
        SmartPayCompanyOptions options =
            await _smartPaySettings.GetOptionsForNetworkAsync(networkId, ct);
        UnifiedSubscriptionEnd? unified = options.EffectiveUnifiedEnd;
        if (!client.AccountExpirationDate.HasValue)
        {
            client.AccountExpirationDate =
                SubscriptionRenewalMath.ResolveDefaultNewClientExpiration(DateTime.Now, unified);
            return;
        }

        // حقول date تفقد الوقت وتصل 00:00 — نطبّق ساعة الشركة فقط عند منتصف الليل
        if (unified.HasValue
            && client.AccountExpirationDate.Value.TimeOfDay == TimeSpan.Zero)
        {
            client.AccountExpirationDate =
                SubscriptionRenewalMath.ApplyUnifiedEndTime(client.AccountExpirationDate.Value, unified.Value);
        }
    }

    public async Task<bool?> TryCheckUserExistsOnMikroTikAsync(string username, int serverId)
    {
        try
        {
            return await _mikroTik.CheckUserExists(username, serverId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "خطأ أثناء التحقق من وجود المستخدم {UserName} على المايكروتك", username);
            return null;
        }
    }

    public async Task<ClientOperationOutcome> DeleteClientAsync(int clientId, int networkId, CancellationToken ct = default)
    {
        Client? client = await Db.Clients
            .FirstOrDefaultAsync(c => c.Id == clientId && c.NetworkId == networkId, ct);
        if (client == null)
        {
            return ClientOperationOutcome.NotFoundClient();
        }

        try
        {
            string? mikroTikWarning = null;
            if (client.MikroTikServerId.HasValue && !string.IsNullOrEmpty(client.UserName))
            {
                try
                {
                    await _mikroTik.DeletePPPoEUser(client.UserName, client.MikroTikServerId.Value);
                }
                catch (Exception mikroTikEx) when (MikroTikErrorFormatter.IsUnreachable(mikroTikEx))
                {
                    mikroTikWarning = MikroTikErrorFormatter.Format(
                        "تم حذف المشترك من النظام، لكن تعذر حذفه من MikroTik",
                        mikroTikEx);
                    _logger.LogWarning(
                        mikroTikEx,
                        "Deleted client {ClientId}/{UserName} from database after MikroTik delete failed",
                        client.Id,
                        client.UserName);
                }
            }

            await DeleteClientFromDatabaseAsync(client, ct);
            return ClientOperationOutcome.Success(
                mikroTikWarning
                ?? "تم حذف العميل بنجاح من قاعدة البيانات والمايكروتك");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete client {ClientId}", clientId);
            return ClientOperationOutcome.Fail(
                MikroTikErrorFormatter.Format("حدث خطأ أثناء حذف العميل", ex));
        }
    }

    public async Task<BulkDeleteClientsResult> BulkDeleteSelectedAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        IReadOnlyDictionary<int, IReadOnlyList<int>>? perClientServerIds = null,
        CancellationToken ct = default)
    {
        // سقف لكل طلب (مثل التجميد): الواجهة ترسل على دفعات لتجنب Cloudflare 524.
        int[] ids = (clientIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().Take(25).ToArray();
        if (ids.Length == 0)
        {
            return BulkDeleteClientsResult.Fail("لم يتم تحديد أي مشترك.");
        }

        List<Client> clients = await Db.Clients
            .Include(c => c.ServerPresences)
            .Where(c => c.NetworkId == networkId && ids.Contains(c.Id))
            .ToListAsync(ct);

        int notFound = ids.Length - clients.Count;
        if (clients.Count == 0)
        {
            return BulkDeleteClientsResult.Ok(
                ids.Length,
                deleted: 0,
                presenceTrimmed: 0,
                failed: 0,
                notFound,
                mikroTikWarnings: 0,
                "لا يوجد مشتركين للحذف ضمن الشبكة الحالية.",
                []);
        }

        Dictionary<int, int[]> targetsByClient = new(clients.Count);
        List<(int ClientId, int ServerId, string UserName)> mtDeletes = [];
        List<string> errors = [];
        int skippedNoServers = 0;

        foreach (Client client in clients)
        {
            IReadOnlyList<int> presence = await ClientServerPresenceHelper.GetPppoeServerIdsAsync(
                Db,
                client.Id,
                client.MikroTikServerId,
                client.ActiveServingServerId,
                ct);

            int[] selected;
            if (perClientServerIds != null
                && perClientServerIds.TryGetValue(client.Id, out IReadOnlyList<int>? mapped)
                && mapped is { Count: > 0 })
            {
                HashSet<int> wanted = mapped.Where(id => id > 0).ToHashSet();
                selected = presence.Where(wanted.Contains).Distinct().ToArray();
            }
            else
            {
                selected = presence.ToArray();
            }

            if (selected.Length == 0)
            {
                skippedNoServers++;
                if (errors.Count < 20)
                {
                    errors.Add($"#{client.Id}: لم يُحدَّد أي سيرفر صالح للحذف.");
                }

                continue;
            }

            targetsByClient[client.Id] = selected;
            if (!string.IsNullOrWhiteSpace(client.UserName))
            {
                string userName = client.UserName.Trim();
                foreach (int serverId in selected)
                {
                    mtDeletes.Add((client.Id, serverId, userName));
                }
            }
        }

        int mikroTikWarnings = 0;
        HashSet<int> mikroTikWarnedClientIds = [];

        foreach (IGrouping<int, (int ClientId, int ServerId, string UserName)> group in mtDeletes.GroupBy(x => x.ServerId))
        {
            ct.ThrowIfCancellationRequested();
            string[] userNames = group
                .Select(x => x.UserName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            int[] affectedClientIds = group.Select(x => x.ClientId).Distinct().ToArray();

            try
            {
                BulkDeletePppoeUsersResult mtResult = await _mikroTik.DeletePPPoEUsersFromServerAsync(
                    group.Key,
                    userNames,
                    ct);

                if (!mtResult.Success || mtResult.FailedCount > 0)
                {
                    foreach (int clientId in affectedClientIds)
                    {
                        mikroTikWarnedClientIds.Add(clientId);
                    }

                    mikroTikWarnings += affectedClientIds.Length;
                    if (errors.Count < 20)
                    {
                        errors.Add(
                            string.IsNullOrWhiteSpace(mtResult.Message)
                                ? $"سيرفر #{group.Key}: تعذر حذف بعض الحسابات من MikroTik."
                                : $"سيرفر #{group.Key}: {mtResult.Message}");
                    }

                    foreach (string err in mtResult.Errors.Take(Math.Max(0, 20 - errors.Count)))
                    {
                        errors.Add(err);
                    }
                }
            }
            catch (Exception ex) when (MikroTikErrorFormatter.IsUnreachable(ex))
            {
                foreach (int clientId in affectedClientIds)
                {
                    mikroTikWarnedClientIds.Add(clientId);
                }

                mikroTikWarnings += affectedClientIds.Length;
                if (errors.Count < 20)
                {
                    errors.Add(MikroTikErrorFormatter.Format(
                        $"سيرفر #{group.Key}: تم المتابعة رغم تعذر MikroTik",
                        ex));
                }

                _logger.LogWarning(
                    ex,
                    "Bulk delete continuing after MikroTik unreachable on server {ServerId}",
                    group.Key);
            }
            catch (Exception ex)
            {
                foreach (int clientId in affectedClientIds)
                {
                    mikroTikWarnedClientIds.Add(clientId);
                }

                mikroTikWarnings += affectedClientIds.Length;
                if (errors.Count < 20)
                {
                    errors.Add(MikroTikErrorFormatter.Format(
                        $"سيرفر #{group.Key}: تعذر الحذف من MikroTik",
                        ex));
                }

                _logger.LogWarning(
                    ex,
                    "Bulk delete MikroTik failure on server {ServerId}; continuing with database update",
                    group.Key);
            }
        }

        int deleted = 0;
        int presenceTrimmed = 0;
        int failed = skippedNoServers;

        foreach (Client client in clients)
        {
            if (!targetsByClient.TryGetValue(client.Id, out int[]? selectedServers))
            {
                continue;
            }

            ct.ThrowIfCancellationRequested();
            try
            {
                IReadOnlyList<int> presence = await ClientServerPresenceHelper.GetPppoeServerIdsAsync(
                    Db,
                    client.Id,
                    client.MikroTikServerId,
                    client.ActiveServingServerId,
                    ct);

                HashSet<int> selectedSet = selectedServers.ToHashSet();
                int[] remaining = presence.Where(id => !selectedSet.Contains(id)).ToArray();

                if (remaining.Length == 0)
                {
                    await DeleteClientFromDatabaseAsync(client, ct);
                    deleted++;
                    if (mikroTikWarnedClientIds.Contains(client.Id) && errors.Count < 20)
                    {
                        errors.Add($"#{client.Id}: حُذف من قاعدة البيانات مع تحذير MikroTik.");
                    }

                    continue;
                }

                await TrimClientPresenceAsync(client, selectedSet, remaining, ct);
                presenceTrimmed++;
                if (mikroTikWarnedClientIds.Contains(client.Id) && errors.Count < 20)
                {
                    errors.Add($"#{client.Id}: أُزيل من السيرفرات المختارة مع تحذير MikroTik.");
                }
            }
            catch (Exception ex)
            {
                failed++;
                if (errors.Count < 20)
                {
                    errors.Add($"#{client.Id}: {MikroTikErrorFormatter.Format("فشل تحديث قاعدة البيانات", ex)}");
                }

                _logger.LogError(ex, "Failed bulk delete/trim for client {ClientId}", client.Id);
            }
        }

        string message;
        if (deleted > 0 || presenceTrimmed > 0)
        {
            List<string> parts = [];
            if (deleted > 0)
            {
                parts.Add($"حُذف نهائياً {deleted}");
            }

            if (presenceTrimmed > 0)
            {
                parts.Add($"أُزيل من سيرفرات مختارة {presenceTrimmed}");
            }

            message = string.Join("، ", parts) + $" من {ids.Length} مشتركاً."
                      + (mikroTikWarnings > 0 ? $" تحذير MikroTik: {mikroTikWarnings}." : string.Empty)
                      + (failed > 0 ? $" فشل {failed}." : string.Empty)
                      + (notFound > 0 ? $" غير موجود: {notFound}." : string.Empty);
        }
        else
        {
            message = "تعذر حذف المشتركين المحددين.";
        }

        return BulkDeleteClientsResult.Ok(
            ids.Length,
            deleted,
            presenceTrimmed,
            failed,
            notFound,
            mikroTikWarnings,
            message,
            errors);
    }

    /// <summary>
    /// يزيل حضور المشترك من السيرفرات المختارة مع الإبقاء على السجل إن بقي حضور آخر.
    /// </summary>
    private async Task TrimClientPresenceAsync(
        Client client,
        HashSet<int> removedServerIds,
        IReadOnlyList<int> remainingServerIds,
        CancellationToken ct)
    {
        if (remainingServerIds.Count == 0)
        {
            throw new InvalidOperationException("لا يمكن تقليم الحضور دون سيرفر متبقٍ.");
        }

        List<ClientServerPresence> toRemove = client.ServerPresences
            .Where(p => removedServerIds.Contains(p.MikroTikServerId))
            .ToList();
        if (toRemove.Count > 0)
        {
            Db.ClientServerPresences.RemoveRange(toRemove);
        }

        int newHome = remainingServerIds[0];
        if (client.MikroTikServerId is int home && removedServerIds.Contains(home))
        {
            client.MikroTikServerId = newHome;
        }

        if (client.ActiveServingServerId is int active && removedServerIds.Contains(active))
        {
            client.ActiveServingServerId = client.MikroTikServerId ?? newHome;
        }

        if (!client.MikroTikServerId.HasValue || client.MikroTikServerId.Value <= 0)
        {
            client.MikroTikServerId = newHome;
        }

        if (!client.ActiveServingServerId.HasValue || client.ActiveServingServerId.Value <= 0)
        {
            client.ActiveServingServerId = client.MikroTikServerId;
        }

        client.IsCrossServerDuplicate = remainingServerIds.Count > 1;
        client.LastUpdated = DateTime.Now;

        await ClientServerPresenceHelper.UpsertPresenceAsync(
            Db,
            client.Id,
            client.MikroTikServerId!.Value,
            ClientServerPresenceRole.Primary,
            ct);

        await Db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// يحذف المشترك من قاعدة البيانات فقط (بعد حذف MikroTik مسبقاً أو عند عدم الحاجة إليه).
    /// </summary>
    private async Task DeleteClientFromDatabaseAsync(Client client, CancellationToken ct)
    {
        int deletedId = client.Id;
        int? clientNetworkId = client.NetworkId;
        string? userName = client.UserName;

        await RemoveClientDependentRecordsAsync(deletedId, ct);
        await DeleteLinkedPortalUsersAsync(client, ct);

        Db.Clients.Remove(client);
        await ClientCrossServerDuplicate.RefreshRemainingAsync(
            Db,
            clientNetworkId,
            userName,
            deletedId,
            ct);
        await Db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// يحذف حساب بوابة المشترك المرتبط حتى يمكن إعادة استخدام نفس اسم المستخدم لاحقاً.
    /// </summary>
    private async Task DeleteLinkedPortalUsersAsync(Client client, CancellationToken ct)
    {
        List<ApplicationUser> linked = await Db.Users
            .Where(u => u.ClientId == client.Id)
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(client.UserName))
        {
            string normalized = client.UserName.Trim();
            List<ApplicationUser> orphansByName = await Db.Users
                .Where(u => u.ClientId == null && u.UserName == normalized)
                .ToListAsync(ct);
            foreach (ApplicationUser orphan in orphansByName)
            {
                if (linked.All(u => u.Id != orphan.Id))
                {
                    linked.Add(orphan);
                }
            }
        }

        foreach (ApplicationUser user in linked)
        {
            IList<string> roles = await _userManager.GetRolesAsync(user);
            bool hasNonClientRole = roles.Any(role =>
                !string.Equals(role, RoleNames.Client, StringComparison.OrdinalIgnoreCase));
            if (hasNonClientRole)
            {
                user.ClientId = null;
                await _userManager.UpdateAsync(user);
                _logger.LogWarning(
                    "Skipped deleting portal user {UserId}/{UserName} linked to client {ClientId} because it has elevated roles",
                    user.Id,
                    user.UserName,
                    client.Id);
                continue;
            }

            IdentityResult deleteResult = await _userManager.DeleteAsync(user);
            if (!deleteResult.Succeeded)
            {
                _logger.LogWarning(
                    "Failed deleting portal user {UserId}/{UserName} for client {ClientId}: {Errors}",
                    user.Id,
                    user.UserName,
                    client.Id,
                    string.Join(", ", deleteResult.Errors.Select(e => e.Description)));
                user.ClientId = null;
                await _userManager.UpdateAsync(user);
                continue;
            }

            ApplicationUser? stillTracked = await Db.Users.FirstOrDefaultAsync(u => u.Id == user.Id, ct);
            if (stillTracked != null)
            {
                Db.Users.Remove(stillTracked);
            }
        }
    }

    /// <summary>
    /// يحذف السجلات المرتبطة بـ Restrict قبل حذف المشترك (فواتير التركيب، الصيانة، الشحن...).
    /// </summary>
    private async Task RemoveClientDependentRecordsAsync(int clientId, CancellationToken ct)
    {
        List<int> installationInvoiceIds = await Db.SubscriberInstallationInvoices
            .AsNoTracking()
            .Where(i => i.ClientId == clientId)
            .Select(i => i.Id)
            .ToListAsync(ct);

        if (installationInvoiceIds.Count > 0)
        {
            List<SubscriberInstallationInvoicePayment> payments = await Db.SubscriberInstallationInvoicePayments
                .Where(p => installationInvoiceIds.Contains(p.SubscriberInstallationInvoiceId))
                .ToListAsync(ct);
            if (payments.Count > 0)
            {
                Db.SubscriberInstallationInvoicePayments.RemoveRange(payments);
            }

            List<SubscriberInstallationInvoiceItem> items = await Db.SubscriberInstallationInvoiceItems
                .Where(i => installationInvoiceIds.Contains(i.SubscriberInstallationInvoiceId))
                .ToListAsync(ct);
            if (items.Count > 0)
            {
                Db.SubscriberInstallationInvoiceItems.RemoveRange(items);
            }

            List<SubscriberInstallationInvoice> invoices = await Db.SubscriberInstallationInvoices
                .Where(i => i.ClientId == clientId)
                .ToListAsync(ct);
            Db.SubscriberInstallationInvoices.RemoveRange(invoices);
        }

        // قبل Cascade على طلبات الصيانة: فواتير الصيانة Restrict على العميل والطلب.
        List<MaintenanceInvoice> maintenanceInvoices = await Db.MaintenanceInvoices
            .Where(m => m.ClientId == clientId)
            .ToListAsync(ct);
        if (maintenanceInvoices.Count > 0)
        {
            Db.MaintenanceInvoices.RemoveRange(maintenanceInvoices);
        }

        List<ClientWalletTopUpRequest> walletTopUps = await Db.ClientWalletTopUpRequests
            .Where(r => r.ClientId == clientId)
            .ToListAsync(ct);
        if (walletTopUps.Count > 0)
        {
            Db.ClientWalletTopUpRequests.RemoveRange(walletTopUps);
        }

        List<ClientTopUpTransaction> topUps = await Db.ClientTopUpTransactions
            .Where(t => t.ClientId == clientId)
            .ToListAsync(ct);
        if (topUps.Count > 0)
        {
            Db.ClientTopUpTransactions.RemoveRange(topUps);
        }

        List<CollectionPointRenewalRequest> renewalRequests = await Db.CollectionPointRenewalRequests
            .Where(r => r.ClientId == clientId)
            .ToListAsync(ct);
        if (renewalRequests.Count > 0)
        {
            Db.CollectionPointRenewalRequests.RemoveRange(renewalRequests);
        }

        // محادثات خدمة العملاء: ClientId اختياري + FK بدون CASCADE — نفّك الربط بدل منع الحذف.
        List<CustomerServiceConversation> csConversations = await Db.CustomerServiceConversations
            .Where(c => c.ClientId == clientId)
            .ToListAsync(ct);
        if (csConversations.Count > 0)
        {
            foreach (CustomerServiceConversation conv in csConversations)
            {
                conv.ClientId = null;
                conv.UpdatedAtUtc = DateTime.UtcNow;
            }
        }

        List<CustomerServiceOutreachLog> outreachLogs = await Db.CustomerServiceOutreachLogs
            .Where(l => l.ClientId == clientId)
            .ToListAsync(ct);
        if (outreachLogs.Count > 0)
        {
            Db.CustomerServiceOutreachLogs.RemoveRange(outreachLogs);
        }
    }
}
