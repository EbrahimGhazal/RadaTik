using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.MikroTik;

namespace RadaTik.Services.Clients;

public sealed partial class ClientMikroTikLifecycleService
{
    private async Task<ClientOperationOutcome> SyncClientToMikroTikCoreAsync(Client client)
    {
        if (!client.MikroTikServerId.HasValue || string.IsNullOrEmpty(client.UserName))
        {
            return ClientOperationOutcome.Fail("لا يمكن المزامنة: لم يتم تحديد خادم المايكروتك أو اسم المستخدم");
        }

        if (!string.IsNullOrWhiteSpace(client.Profile?.Name))
        {
            client.ProfileName = client.Profile.Name;
        }

        if (string.IsNullOrWhiteSpace(client.ProfileName))
        {
            return ClientOperationOutcome.Fail("لا يمكن المزامنة: لم يتم تحديد بروفايل للمشترك في قاعدة البيانات");
        }

        if (string.IsNullOrEmpty(client.Password))
        {
            return ClientOperationOutcome.Fail("لا يمكن المزامنة: كلمة المرور غير موجودة في قاعدة البيانات");
        }

        try
        {
            // مسار واحد (تحديث أو إضافة إن لم يوجد) — ينشئ البروفايل على MikroTik عند الحاجة.
            await _mikroTik.UpdatePPPoEUser(client);
            return ClientOperationOutcome.Success(
                "تمت مزامنة المشترك مع MikroTik من بيانات النظام (كلمة المرور والبروفايل وحالة التفعيل).");
        }
        catch (Exception ex)
        {
            return ClientOperationOutcome.Fail(MikroTikErrorFormatter.Format("خطأ في المزامنة مع المايكروتك", ex));
        }
    }

    public Task<ClientOperationOutcome> SetAccountExpirationDateAsync(
        int clientId,
        int networkId,
        DateTime expirationDate,
        CancellationToken ct = default) =>
        _expiration.SetAccountExpirationDateAsync(clientId, networkId, expirationDate, ct);

    public Task<BulkExpirationUpdateResult> BulkSetAccountExpirationAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        DateTime expirationDate,
        bool applyToAllInNetwork,
        CancellationToken ct = default) =>
        _expiration.BulkSetAccountExpirationAsync(networkId, clientIds, expirationDate, applyToAllInNetwork, ct);

    public Task<int> HealInactiveClientsWithValidExpirationAsync(CancellationToken ct = default) =>
        _expiration.HealInactiveClientsWithValidExpirationAsync(ct);

    public async Task<BulkCopyAccountsToServerResult> BulkCopyAccountsToServerAsync(
        int networkId,
        int targetServerId,
        IReadOnlyList<int>? clientIds,
        bool applyToAllInNetwork,
        bool removeFromSource = true,
        CancellationToken ct = default)
    {
        bool serverExists = await Db.MikroTikServers.AnyAsync(
            s => s.Id == targetServerId && s.NetworkId == networkId && s.IsActive,
            ct);
        if (!serverExists)
        {
            return BulkCopyAccountsToServerResult.Fail("السيرفر المطلوب غير موجود أو لا يتبع الشبكة الحالية.");
        }

        IQueryable<Client> query = Db.Clients
            .AsNoTracking()
            .Where(c => c.NetworkId == networkId);

        if (!applyToAllInNetwork)
        {
            int[] ids = (clientIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToArray();
            if (ids.Length == 0)
            {
                return BulkCopyAccountsToServerResult.Fail("لم يتم تحديد أي مشترك.");
            }

            query = query.Where(c => ids.Contains(c.Id));
        }

        List<Client> clients = await query.ToListAsync(ct);
        if (!removeFromSource)
        {
            clients = clients.Where(c => c.MikroTikServerId != targetServerId).ToList();
        }

        if (clients.Count == 0)
        {
            return BulkCopyAccountsToServerResult.Fail(
                removeFromSource
                    ? "لا يوجد مشتركين لنقل حساباتهم."
                    : "لا يوجد مشتركين لنسخ حساباتهم إلى البرج المحدد.");
        }

        await FillMissingProfileNamesAsync(clients, ct);

        BulkAddPppoeUsersResult copyResult = await _mikroTik.AddPPPoEUsersToServerAsync(
            targetServerId,
            clients,
            ct);

        if (!copyResult.Success)
        {
            return BulkCopyAccountsToServerResult.Fail(
                copyResult.Message ?? (removeFromSource
                    ? "فشل نقل الحسابات إلى السيرفر."
                    : "فشل نسخ الحسابات إلى السيرفر."));
        }

        HashSet<int> placedIds = copyResult.PlacedClientIds.Where(id => id > 0).ToHashSet();
        List<string> errors = copyResult.Errors.ToList();
        int removedFromOld = 0;
        int reassigned = 0;
        int cloned = 0;

        if (removeFromSource)
        {
            List<IGrouping<int, Client>> oldServerGroups = clients
                .Where(c =>
                    placedIds.Contains(c.Id)
                    && c.MikroTikServerId.HasValue
                    && c.MikroTikServerId.Value != targetServerId
                    && !string.IsNullOrWhiteSpace(c.UserName))
                .GroupBy(c => c.MikroTikServerId!.Value)
                .ToList();

            foreach (IGrouping<int, Client> group in oldServerGroups)
            {
                ct.ThrowIfCancellationRequested();
                string[] oldUserNames = group
                    .Select(c => c.UserName!.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                BulkDeletePppoeUsersResult deleteResult = await _mikroTik.DeletePPPoEUsersFromServerAsync(
                    group.Key,
                    oldUserNames,
                    ct);

                if (!deleteResult.Success)
                {
                    errors.Add(deleteResult.Message);
                    continue;
                }

                removedFromOld += deleteResult.DeletedCount;
                errors.AddRange(deleteResult.Errors);
            }

            if (placedIds.Count > 0)
            {
                await ClientServerPresenceHelper.SyncHomePresenceAfterMoveAsync(
                    Db,
                    networkId,
                    targetServerId,
                    placedIds,
                    ct);
                reassigned = placedIds.Count;
            }
        }
        else if (placedIds.Count > 0)
        {
            // نسخ failover: حضور Standby + ActiveServingServerId بدون صف Client مكرر
            cloned = await ClientServerPresenceHelper.LinkFailoverPresenceAsync(
                Db,
                networkId,
                targetServerId,
                placedIds,
                ct);
        }

        string message = removeFromSource
            ? $"تم نقل الحسابات إلى البرج الجديد: أُضيف {copyResult.AddedCount}، موجود مسبقاً {copyResult.SkippedExistingCount}، حُذف من السابق {removedFromOld}، حُدّث في قاعدة البيانات {reassigned}، غير مكتمل {copyResult.SkippedInvalidCount}، فشل {copyResult.FailedCount}."
            : $"تم تجهيز النسخ الاحتياطي دون تكرار المشترك: أُضيف {copyResult.AddedCount} على MikroTik، موجود مسبقاً {copyResult.SkippedExistingCount}، رُبط حضور {cloned} مشتركاً على البرج الاحتياطي (محفظة وبوابة واحدة)، غير مكتمل {copyResult.SkippedInvalidCount}، فشل {copyResult.FailedCount}.";

        return BulkCopyAccountsToServerResult.Ok(
            clients.Count,
            copyResult.AddedCount,
            copyResult.SkippedExistingCount,
            copyResult.SkippedInvalidCount,
            copyResult.FailedCount,
            reassigned,
            removedFromOld,
            message,
            errors.Take(20).ToList(),
            cloned);
    }

    public async Task<BulkChangeProfileResult> BulkChangeProfileAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        int profileId,
        IReadOnlyDictionary<int, IReadOnlyList<int>>? perClientServerIds = null,
        CancellationToken ct = default)
    {
        int[] ids = (clientIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return BulkChangeProfileResult.Fail("لم يتم تحديد أي مشترك.");
        }

        if (profileId <= 0)
        {
            return BulkChangeProfileResult.Fail("الرجاء اختيار بروفايل صالح.");
        }

        List<Client> clients = await Db.Clients
            .Where(c => c.NetworkId == networkId && ids.Contains(c.Id))
            .ToListAsync(ct);

        if (clients.Count == 0)
        {
            return BulkChangeProfileResult.Fail("لا يوجد مشتركين لتحديثهم ضمن الشبكة الحالية.");
        }

        if (clients.Any(c => !c.MikroTikServerId.HasValue || c.MikroTikServerId.Value <= 0))
        {
            return BulkChangeProfileResult.Fail(
                "بعض المحددين غير مرتبطين بسيرفر MikroTik. عيّن السيرفر أولاً أو أزلهم من التحديد.");
        }

        int[] distinctServers = clients
            .Select(c => c.MikroTikServerId!.Value)
            .Distinct()
            .ToArray();

        if (distinctServers.Length > 1)
        {
            return BulkChangeProfileResult.Fail(
                "يجب أن يكون المحددون على نفس السيرفر لتغيير البروفايل. حدّد مشتركي سيرفر واحد فقط.");
        }

        int serverId = distinctServers[0];

        Profile? profile = await Db.Profiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.Id == profileId
                     && p.IsActive
                     && p.MikroTikServerId == serverId
                     && Db.MikroTikServers.Any(s => s.Id == serverId && s.NetworkId == networkId),
                ct);

        if (profile is null)
        {
            return BulkChangeProfileResult.Fail(
                "البروفايل المحدد غير موجود على سيرفر المشتركين أو غير نشط.");
        }

        DateTime now = AppClock.Now;
        foreach (Client client in clients)
        {
            client.ProfileId = profile.Id;
            client.ProfileName = profile.Name;
            client.LastUpdated = now;
        }

        // SaveChanges يطلق MikroTikSaveChangesInterceptor → طابور المزامنة التلقائي.
        // لا نعيد UpdatePPPoEUser هنا بشكل متسلسل (اتصال جديد لكل مشترك + قطع جلسة)
        // لأن ذلك يتجاوز غالباً مهلة البروكسي (~60ث) فيظهر خطأ في المتصفح رغم نجاح التحديث.
        await Db.SaveChangesAsync(ct);

        int disconnected = 0;
        List<string> errors = new();

        // قطع الجلسات على السيرفرات المختارة (أو السيرفر الأساسي) لتطبيق السرعة فوراً.
        using CancellationTokenSource disconnectBudget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        disconnectBudget.CancelAfter(TimeSpan.FromSeconds(15));
        foreach (Client client in clients)
        {
            if (disconnectBudget.IsCancellationRequested)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(client.UserName))
            {
                continue;
            }

            IReadOnlyList<int> disconnectServers;
            if (perClientServerIds != null
                && perClientServerIds.TryGetValue(client.Id, out IReadOnlyList<int>? mapped)
                && mapped is { Count: > 0 })
            {
                disconnectServers = mapped.Where(id => id > 0).Distinct().ToArray();
            }
            else
            {
                disconnectServers = [serverId];
            }

            foreach (int targetServerId in disconnectServers)
            {
                if (disconnectBudget.IsCancellationRequested)
                {
                    break;
                }

                try
                {
                    Task disconnectTask = _mikroTik.DisconnectActiveUser(targetServerId, client.UserName!);
                    Task winner = await Task.WhenAny(disconnectTask, Task.Delay(2500, disconnectBudget.Token));
                    if (winner != disconnectTask)
                    {
                        break;
                    }

                    await disconnectTask;
                    disconnected++;
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    // لا جلسة نشطة أو تعذر القطع — السرعة تُحدَّث على السرّ عبر الطابور وتُطبَّق عند إعادة الاتصال.
                }
            }
        }

        string message =
            $"تم تغيير البروفايل إلى «{profile.Name}» لـ {clients.Count} مشتركاً في قاعدة البيانات. " +
            "تتم مزامنة MikroTik تلقائياً في الخلفية" +
            (disconnected > 0
                ? $"، وتم قطع {disconnected} جلسة نشطة لتطبيق السرعة فوراً."
                : ".");

        return BulkChangeProfileResult.Ok(
            clients.Count,
            clients.Count,
            clients.Count(c => !string.IsNullOrWhiteSpace(c.UserName)),
            0,
            serverId,
            profile.Name,
            message,
            errors.Take(20).ToList());
    }

    public async Task<ClientOperationOutcome> EndFailoverAsync(
        int clientId,
        int networkId,
        bool removeStandbyAccounts = true,
        CancellationToken ct = default) =>
        await ClientServerPresenceHelper.EndFailoverAsync(
            Db,
            _mikroTik,
            clientId,
            networkId,
            removeStandbyAccounts,
            ct);

    private async Task<int> FreezeOnPresenceServersAsync(
        Client client,
        bool freeze,
        IReadOnlyList<int>? targetServerIds,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(client.UserName))
        {
            throw new InvalidOperationException("اسم المستخدم غير محدد");
        }

        IReadOnlyList<int> presenceIds = await ClientServerPresenceHelper.GetPppoeServerIdsAsync(
            Db,
            client.Id,
            client.MikroTikServerId,
            client.ActiveServingServerId,
            ct);

        if (presenceIds.Count == 0)
        {
            throw new InvalidOperationException("لم يتم تحديد خادم المايكروتك");
        }

        int[] serverIds;
        if (targetServerIds is { Count: > 0 })
        {
            HashSet<int> wanted = targetServerIds.Where(id => id > 0).ToHashSet();
            serverIds = presenceIds.Where(wanted.Contains).ToArray();
            if (serverIds.Length == 0)
            {
                throw new InvalidOperationException(
                    "لا يوجد تقاطع بين السيرفرات المختارة وسيرفرات حضور هذا المشترك");
            }
        }
        else
        {
            serverIds = presenceIds.ToArray();
        }

        List<string> errors = [];
        int applied = 0;
        foreach (int serverId in serverIds)
        {
            try
            {
                if (freeze)
                {
                    await _mikroTik.FreezeAccount(serverId, client.UserName);
                }
                else
                {
                    await _mikroTik.UnfreezeAccount(serverId, client.UserName);
                }

                applied++;
            }
            catch (Exception ex)
            {
                errors.Add($"سيرفر {serverId}: {ex.Message}");
            }
        }

        if (applied == 0)
        {
            throw new InvalidOperationException(string.Join("؛ ", errors.Take(3)));
        }

        return applied;
    }

    private async Task FillMissingProfileNamesAsync(List<Client> clients, CancellationToken ct)
    {
        int[] profileIds = clients
            .Where(c => string.IsNullOrWhiteSpace(c.ProfileName) && c.ProfileId > 0)
            .Select(c => c.ProfileId)
            .Distinct()
            .ToArray();
        if (profileIds.Length == 0)
        {
            return;
        }

        Dictionary<int, string> names = await Db.Profiles
            .AsNoTracking()
            .Where(p => profileIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, ct);

        foreach (Client client in clients)
        {
            if (!string.IsNullOrWhiteSpace(client.ProfileName))
            {
                continue;
            }

            if (names.TryGetValue(client.ProfileId, out string? profileName))
            {
                client.ProfileName = profileName;
            }
        }
    }

    private Task<Client?> LoadClientAsync(int clientId, int networkId, CancellationToken ct) =>
        ClientMikroTikLifecycleSupport.LoadClientAsync(Db, clientId, networkId, ct);

}
