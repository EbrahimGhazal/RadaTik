using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.CustomerService;
using RadaTik.Services.Profiles;

namespace RadaTik.Services.PriceOffers;

public sealed class CompanyPriceOfferService(
    ApplicationDbContext db,
    IClientMikroTikLifecycleService lifecycle,
    IClientWalletTopUpService walletTopUp,
    IProfileBulkPricingService profileBulkPricing,
    ICustomerServiceSocialPostService socialPosts)
    : ApplicationServiceBase(db), ICompanyPriceOfferService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public async Task<IReadOnlyList<CompanyPriceOffer>> ListAsync(int selectedNetworkId, CancellationToken ct = default)
    {
        int? companyId = await ResolveCompanyNetworkIdAsync(selectedNetworkId, ct);
        if (companyId == null)
        {
            return [];
        }

        return await Db.CompanyPriceOffers
            .AsNoTracking()
            .Where(x => x.CompanyNetworkId == companyId.Value)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(100)
            .ToListAsync(ct);
    }

    public async Task<PriceOfferCreatePageModel?> BuildCreatePageAsync(
        int selectedNetworkId,
        CompanyPriceOfferScenario scenario,
        int? expiryWindowDays = null,
        CancellationToken ct = default)
    {
        Network? scope = await Db.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == selectedNetworkId, ct);
        PriceOfferScenarioTemplate? template = PriceOfferScenarioCatalog.Get(scenario);
        if (scope == null || template == null)
        {
            return null;
        }

        int windowDays = expiryWindowDays
            ?? template.DefaultExpiryWindowDays
            ?? 14;

        bool loadProfiles = template.NeedsProfiles || template.SupportsProfileMode;
        bool loadClients = template.NeedsClients || template.SupportsVipMode || template.SupportsTopUpMode;

        List<PriceOfferProfileOption> profiles = [];
        if (loadProfiles)
        {
            profiles = await Db.Profiles
                .AsNoTracking()
                .Where(p => p.NetworkId == selectedNetworkId)
                .OrderBy(p => p.Name)
                .Select(p => new PriceOfferProfileOption
                {
                    Id = p.Id,
                    Name = p.Name,
                    Price = p.Price,
                    ServerName = p.MikroTikServer != null ? p.MikroTikServer.Name : null
                })
                .Take(200)
                .ToListAsync(ct);
        }

        List<PriceOfferClientOption> clients = [];
        if (loadClients)
        {
            clients = await LoadClientOptionsAsync(selectedNetworkId, template.ClientFilter, windowDays, take: 400, ct);
        }

        return new PriceOfferCreatePageModel
        {
            Template = template,
            ScopeNetworkId = selectedNetworkId,
            ScopeNetworkName = scope.Name,
            SuggestedExpiryWindowDays = template.DefaultExpiryWindowDays.HasValue ? windowDays : null,
            Profiles = profiles,
            Clients = clients
        };
    }

    public async Task<PriceOfferDetailsPageModel?> GetDetailsAsync(
        int selectedNetworkId,
        int offerId,
        CancellationToken ct = default)
    {
        CompanyPriceOffer? offer = await FindScopedOfferAsync(selectedNetworkId, offerId, track: false, ct);
        if (offer == null)
        {
            return null;
        }

        PriceOfferScenarioTemplate? template = PriceOfferScenarioCatalog.Get(offer.Scenario);
        if (template == null)
        {
            return null;
        }

        CompanyPriceOfferPrimaryAction effective = ResolveStoredAction(template, offer);
        IReadOnlyList<int> clientIds = ParseIdList(offer.ClientIdsJson);
        IReadOnlyList<int> profileIds = ParseIdList(offer.ProfileIdsJson);

        List<PriceOfferClientOption> selectedClients = [];
        if (clientIds.Count > 0)
        {
            selectedClients = await Db.Clients
                .AsNoTracking()
                .Where(c => c.NetworkId == offer.ScopeNetworkId && clientIds.Contains(c.Id))
                .Select(c => new PriceOfferClientOption
                {
                    Id = c.Id,
                    DisplayName = c.Name ?? c.UserName ?? ("#" + c.Id),
                    ProfileName = c.Profile != null ? c.Profile.Name : null,
                    AccountExpirationDate = c.AccountExpirationDate,
                    CreatedDate = c.CreatedDate,
                    IsVip = c.IsVip
                })
                .ToListAsync(ct);
        }

        List<PriceOfferProfileOption> selectedProfiles = [];
        if (profileIds.Count > 0)
        {
            selectedProfiles = await Db.Profiles
                .AsNoTracking()
                .Where(p => p.NetworkId == offer.ScopeNetworkId && profileIds.Contains(p.Id))
                .Select(p => new PriceOfferProfileOption
                {
                    Id = p.Id,
                    Name = p.Name,
                    Price = p.Price,
                    ServerName = p.MikroTikServer != null ? p.MikroTikServer.Name : null
                })
                .ToListAsync(ct);
        }

        PriceOfferImpactSummary impact = await BuildImpactAsync(offer, clientIds, profileIds, ct);

        return new PriceOfferDetailsPageModel
        {
            Offer = offer,
            Template = template,
            EffectiveAction = effective,
            ClientIds = clientIds,
            ProfileIds = profileIds,
            SelectedClients = selectedClients,
            SelectedProfiles = selectedProfiles,
            Impact = impact
        };
    }

    public async Task<PriceOfferOperationResult> CreateAsync(
        int selectedNetworkId,
        PriceOfferCreateCommand command,
        CancellationToken ct = default)
    {
        int? companyId = await ResolveCompanyNetworkIdAsync(selectedNetworkId, ct);
        if (companyId == null)
        {
            return PriceOfferOperationResult.Fail("تعذر تحديد شبكة الشركة.");
        }

        PriceOfferScenarioTemplate? template = PriceOfferScenarioCatalog.Get(command.Scenario);
        if (template == null)
        {
            return PriceOfferOperationResult.Fail("سيناريو العرض غير معروف.");
        }

        string title = (command.Title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            return PriceOfferOperationResult.Fail("عنوان العرض مطلوب.");
        }

        if (command.EndsOn.HasValue && command.StartsOn.HasValue && command.EndsOn < command.StartsOn)
        {
            return PriceOfferOperationResult.Fail("تاريخ الانتهاء يجب أن يكون بعد تاريخ البداية.");
        }

        CompanyPriceOfferPrimaryAction action = PriceOfferScenarioCatalog.ResolveAction(template, command.ActionMode);
        string? validationError = ValidateCreateInputs(template, action, command);
        if (validationError != null)
        {
            return PriceOfferOperationResult.Fail(validationError);
        }

        IReadOnlyList<int> clientIds = NormalizeIds(command.ClientIds);
        IReadOnlyList<int> profileIds = NormalizeIds(command.ProfileIds);
        bool applyToAll = template.SupportsApplyToAll && command.ApplyToAllClients;

        bool needsClients = action is CompanyPriceOfferPrimaryAction.VipDiscount or CompanyPriceOfferPrimaryAction.WalletTopUp;
        bool needsProfiles = action == CompanyPriceOfferPrimaryAction.ProfilePrice;
        bool autoApplyNew = command.Scenario == CompanyPriceOfferScenario.NewSubscriber && command.AutoApplyToNewSubscribers;

        if (needsClients && !applyToAll && clientIds.Count == 0 && !autoApplyNew)
        {
            return PriceOfferOperationResult.Fail("حدّد مشتركاً واحداً على الأقل، أو فعّل التطبيق على كل الشبكة / التطبيق التلقائي للجدد.");
        }

        if (needsProfiles && profileIds.Count == 0)
        {
            return PriceOfferOperationResult.Fail("حدّد باقة واحدة على الأقل لهذا السيناريو.");
        }

        if (command.Scenario == CompanyPriceOfferScenario.Retention && clientIds.Count > 15)
        {
            return PriceOfferOperationResult.Fail("عرض الاحتفاظ مخصّص لمجموعة صغيرة (حتى 15 مشتركاً).");
        }

        bool autoCloseUnsetVip = command.AutoCloseUnsetVip
            || command.Scenario is CompanyPriceOfferScenario.NewSubscriber or CompanyPriceOfferScenario.Retention;

        CompanyPriceOffer offer = new()
        {
            CompanyNetworkId = companyId.Value,
            ScopeNetworkId = selectedNetworkId,
            Scenario = command.Scenario,
            Title = title.Length > 120 ? title[..120] : title,
            Status = CompanyPriceOfferStatus.Draft,
            StartsOn = command.StartsOn,
            EndsOn = command.EndsOn,
            DiscountPercent = command.DiscountPercent,
            FixedAmountSyp = command.FixedAmountSyp,
            UnifiedPriceSyp = command.UnifiedPriceSyp,
            UsePercentTopUp = command.UsePercentTopUp,
            UsePercentPriceCut = command.UsePercentPriceCut,
            ApplyToAllClients = applyToAll,
            ExpiryWindowDays = command.ExpiryWindowDays ?? template.DefaultExpiryWindowDays,
            ActionMode = action,
            CreateSocialPost = command.CreateSocialPost,
            SocialTopic = TrimOrNull(command.SocialTopic, 160) ?? template.DefaultSocialTopic,
            SocialDetail = TrimOrNull(command.SocialDetail, 400) ?? template.DefaultSocialDetail,
            Reason = TrimOrNull(command.Reason, 200) ?? template.DefaultReason,
            ClientIdsJson = applyToAll ? null : SerializeIds(clientIds),
            ProfileIdsJson = SerializeIds(profileIds),
            AutoApplyToNewSubscribers = autoApplyNew,
            AutoCloseRestorePrices = command.AutoCloseRestorePrices,
            AutoCloseUnsetVip = autoCloseUnsetVip,
            CreatedByUserId = command.ActorUserId,
            CreatedByDisplayName = TrimOrNull(command.ActorDisplayName, 120),
            CreatedAtUtc = DateTime.UtcNow
        };

        Db.CompanyPriceOffers.Add(offer);
        await Db.SaveChangesAsync(ct);

        if (!command.ApplyImmediately)
        {
            return PriceOfferOperationResult.Ok("تم حفظ العرض كمسودة.", offer.Id);
        }

        PriceOfferOperationResult apply = await ApplyInternalAsync(offer, command.ActorUserId, command.ActorDisplayName, ct);
        return apply.Success
            ? PriceOfferOperationResult.Ok(apply.Message, offer.Id)
            : PriceOfferOperationResult.Fail($"حُفظت المسودة، لكن التطبيق فشل: {apply.Message}");
    }

    public async Task<PriceOfferOperationResult> ApplyAsync(
        int selectedNetworkId,
        int offerId,
        string actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        CompanyPriceOffer? offer = await FindScopedOfferAsync(selectedNetworkId, offerId, track: true, ct);
        if (offer == null)
        {
            return PriceOfferOperationResult.Fail("العرض غير موجود.");
        }

        if (offer.Status == CompanyPriceOfferStatus.Closed)
        {
            return PriceOfferOperationResult.Fail("لا يمكن تطبيق عرض مغلق.");
        }

        if (offer.Status == CompanyPriceOfferStatus.Active)
        {
            return PriceOfferOperationResult.Fail("العرض مُطبَّق مسبقاً.");
        }

        return await ApplyInternalAsync(offer, actorUserId, actorDisplayName, ct);
    }

    public async Task<PriceOfferOperationResult> CloseAsync(
        int selectedNetworkId,
        int offerId,
        bool restoreProfilePrices,
        bool unsetVip,
        string actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        CompanyPriceOffer? offer = await FindScopedOfferAsync(selectedNetworkId, offerId, track: true, ct);
        if (offer == null)
        {
            return PriceOfferOperationResult.Fail("العرض غير موجود.");
        }

        if (offer.Status == CompanyPriceOfferStatus.Closed)
        {
            return PriceOfferOperationResult.Fail("العرض مغلق مسبقاً.");
        }

        // أغلق فوراً حتى يختفي من بوابة المشترك حتى لو فشل استرجاع الأسعار لاحقاً.
        offer.Status = CompanyPriceOfferStatus.Closed;
        offer.ClosedAtUtc = DateTime.UtcNow;
        await Db.SaveChangesAsync(ct);

        List<string> notes = [];

        try
        {
            if (restoreProfilePrices && !string.IsNullOrWhiteSpace(offer.PreviousProfilePricesJson))
            {
                List<PreviousProfilePrice>? previous = JsonSerializer.Deserialize<List<PreviousProfilePrice>>(
                    offer.PreviousProfilePricesJson, JsonOptions);
                if (previous is { Count: > 0 })
                {
                    int restored = 0;
                    foreach (PreviousProfilePrice item in previous)
                    {
                        ProfileBulkPriceUpdateResult one = await profileBulkPricing.BulkSetPriceAsync(
                            offer.ScopeNetworkId,
                            [item.Id],
                            item.Price,
                            actorDisplayName ?? actorUserId,
                            $"استرجاع سعر بعد إغلاق عرض #{offer.Id}",
                            ct);
                        if (one.Success)
                        {
                            restored += one.UpdatedCount;
                        }
                    }

                    offer.RestoredPricesOnClose = restored > 0;
                    notes.Add($"استرجاع أسعار {restored} باقة");
                }
            }

            if (unsetVip && !offer.ApplyToAllClients)
            {
                IReadOnlyList<int> clientIds = ParseIdList(offer.ClientIdsJson);
                if (clientIds.Count > 0)
                {
                    BulkFreezeClientsResult vip = await lifecycle.BulkSetVipAsync(
                        offer.ScopeNetworkId,
                        clientIds,
                        isVip: false,
                        note: $"إلغاء VIP بعد إغلاق عرض #{offer.Id}",
                        benefitKind: null,
                        discountPercent: null,
                        applyBenefits: false,
                        ct);
                    offer.UnsetVipOnClose = vip.Success;
                    notes.Add(vip.Success ? "إلغاء VIP للمشتركين المحددين" : (vip.Message ?? "تعذر إلغاء VIP"));
                }
            }
        }
        catch (Exception ex)
        {
            notes.Add("تعذر إكمال إجراءات ما بعد الإغلاق: " + ex.Message);
        }

        string closeNote = notes.Count > 0 ? string.Join(" · ", notes) : "أُغلق ودُفن عن المشتركين";
        offer.ResultSummary = AppendSummary(offer.ResultSummary, $"إغلاق: {closeNote}");
        await Db.SaveChangesAsync(ct);

        return PriceOfferOperationResult.Ok($"تم إغلاق العرض. {closeNote}", offer.Id);
    }

    public async Task<PriceOfferOperationResult> HideAsync(
        int selectedNetworkId,
        int offerId,
        string actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        CompanyPriceOffer? offer = await FindScopedOfferAsync(selectedNetworkId, offerId, track: true, ct);
        if (offer == null)
        {
            return PriceOfferOperationResult.Fail("العرض غير موجود.");
        }

        if (offer.Status == CompanyPriceOfferStatus.Closed)
        {
            return PriceOfferOperationResult.Ok("العرض مخفي مسبقاً عن المشتركين.", offer.Id);
        }

        PriceOfferOperationResult closed = await CloseAsync(
            selectedNetworkId,
            offerId,
            restoreProfilePrices: offer.AutoCloseRestorePrices,
            unsetVip: offer.AutoCloseUnsetVip,
            actorUserId,
            actorDisplayName,
            ct);

        if (!closed.Success)
        {
            return closed;
        }

        await CancelOpenClientJoinsAsync(offer, "أُخفي العرض عن المشتركين قبل التفعيل.", ct);
        int purged = await PurgeClientOfferNotificationsAsync(offerId, ct);

        return PriceOfferOperationResult.Ok(
            purged > 0
                ? $"تم إخفاء العرض عن المشتركين وإزالة {purged} إشعاراً مرتبطاً."
                : "تم إخفاء العرض عن المشتركين في بوابة العميل.",
            offerId);
    }

    public async Task<PriceOfferOperationResult> DeleteAsync(
        int selectedNetworkId,
        int offerId,
        string actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        CompanyPriceOffer? offer = await FindScopedOfferAsync(selectedNetworkId, offerId, track: true, ct);
        if (offer == null)
        {
            return PriceOfferOperationResult.Fail("العرض غير موجود.");
        }

        // دائماً أخفِ عن المشتركين أولاً — حتى لو تعذر الحذف النهائي لاحقاً.
        if (offer.Status != CompanyPriceOfferStatus.Closed)
        {
            PriceOfferOperationResult hidden = await HideAsync(
                selectedNetworkId,
                offerId,
                actorUserId,
                actorDisplayName,
                ct);
            if (!hidden.Success)
            {
                return hidden;
            }

            offer = await FindScopedOfferAsync(selectedNetworkId, offerId, track: true, ct);
            if (offer == null)
            {
                return PriceOfferOperationResult.Fail("تعذر إيجاد العرض بعد الإخفاء.");
            }
        }
        else
        {
            await CancelOpenClientJoinsAsync(offer, "حُذف العرض قبل التفعيل. لم يُخصم أي مبلغ.", ct);
            await PurgeClientOfferNotificationsAsync(offerId, ct);
        }

        int chargedCount = await Db.CompanyPriceOfferAcknowledgements.AsNoTracking()
            .CountAsync(a => a.OfferId == offerId
                             && (a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Charged
                                 || a.JoinedAtUtc != null), ct);
        if (chargedCount > 0)
        {
            return PriceOfferOperationResult.Ok(
                $"تم إخفاء العرض عن المشتركين وإلغاء الحجوزات غير المدفوعة. الحذف النهائي معلّق لأن {chargedCount} مشتركاً دُفع مسبقاً — سوِّ يدوياً ثم احذف.",
                offerId);
        }

        string title = offer.Title;
        string? imagePath = offer.ImagePath;

        List<CompanyPriceOfferAcknowledgement> acks = await Db.CompanyPriceOfferAcknowledgements
            .Where(a => a.OfferId == offerId)
            .ToListAsync(ct);
        if (acks.Count > 0)
        {
            Db.CompanyPriceOfferAcknowledgements.RemoveRange(acks);
        }

        await PurgeClientOfferNotificationsAsync(offerId, ct);

        Db.CompanyPriceOffers.Remove(offer);
        await Db.SaveChangesAsync(ct);

        return new PriceOfferOperationResult
        {
            Success = true,
            Message = $"تم حذف العرض «{title}» نهائياً من الشركة ومن واجهة المشتركين (العروض والإشعارات).",
            OfferId = offerId,
            DeletedImagePath = imagePath
        };
    }

    /// <summary>يلغي حجوزات الانضمام غير المدفوعة ويُشعر المشتركين.</summary>
    private async Task CancelOpenClientJoinsAsync(CompanyPriceOffer offer, string reason, CancellationToken ct)
    {
        List<CompanyPriceOfferAcknowledgement> open = await Db.CompanyPriceOfferAcknowledgements
            .Where(a => a.OfferId == offer.Id
                        && a.JoinedAtUtc == null
                        && a.JoinFinanceStatus != PriceOfferJoinFinanceStatus.Charged
                        && a.JoinFinanceStatus != PriceOfferJoinFinanceStatus.Cancelled)
            .ToListAsync(ct);

        if (open.Count == 0)
        {
            return;
        }

        string trimmed = reason.Length > 500 ? reason[..500] : reason;
        List<int> clientIds = [];
        foreach (CompanyPriceOfferAcknowledgement ack in open)
        {
            ack.JoinFinanceStatus = PriceOfferJoinFinanceStatus.Cancelled;
            ack.LastActivationError = trimmed;
            ack.LastActivationAttemptUtc = DateTime.UtcNow;
            clientIds.Add(ack.ClientId);
        }

        await Db.SaveChangesAsync(ct);
        await NotifyClientsOfferReservationCancelledAsync(offer, clientIds.Distinct().ToList(), trimmed, ct);
    }

    private async Task NotifyClientsOfferReservationCancelledAsync(
        CompanyPriceOffer offer,
        IReadOnlyList<int> clientIds,
        string reason,
        CancellationToken ct)
    {
        if (clientIds.Count == 0)
        {
            return;
        }

        Dictionary<int, string> userIds = await Db.Users.AsNoTracking()
            .Where(u => u.ClientId != null && clientIds.Contains(u.ClientId.Value))
            .Select(u => new { ClientId = u.ClientId!.Value, u.Id })
            .ToDictionaryAsync(x => x.ClientId, x => x.Id, ct);

        if (userIds.Count == 0)
        {
            return;
        }

        List<string> keys = userIds.Values
            .Select(uid => $"PriceOfferCancel:{offer.Id}:{uid}")
            .ToList();
        HashSet<string> existing = (await Db.UserNotifications.AsNoTracking()
                .Where(n => keys.Contains(n.Key))
                .Select(n => n.Key)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        string title = "أُلغي حجز عرض أسعار";
        string message =
            $"أُلغي حجز انضمامك لعرض «{TrimForNotify(offer.Title, 60)}». {TrimForNotify(reason, 180)} لم يُخصم أي مبلغ.";
        DateTime now = DateTime.Now;
        List<UserNotification> rows = [];
        foreach ((int clientId, string userId) in userIds)
        {
            _ = clientId;
            string key = $"PriceOfferCancel:{offer.Id}:{userId}";
            if (existing.Contains(key))
            {
                continue;
            }

            rows.Add(new UserNotification
            {
                Key = key,
                UserId = userId,
                NetworkId = offer.ScopeNetworkId,
                Type = NotificationType.PriceOfferAvailable,
                Title = title,
                Message = message,
                CreatedAt = now,
                IsRead = false
            });
        }

        if (rows.Count == 0)
        {
            return;
        }

        Db.UserNotifications.AddRange(rows);
        await Db.SaveChangesAsync(ct);
    }

    /// <summary>يحذف إشعارات «عرض أسعار» المرتبطة بالعرض من صناديق المشتركين.</summary>
    private async Task<int> PurgeClientOfferNotificationsAsync(int offerId, CancellationToken ct)
    {
        string offerPrefix = $"PriceOffer:{offerId}:";
        string cancelPrefix = $"PriceOfferCancel:{offerId}:";
        string offerToken = $":{offerId}:";

        List<UserNotification> notes = await Db.UserNotifications
            .Where(n => n.Type == NotificationType.PriceOfferAvailable
                        && (n.Key.StartsWith(offerPrefix)
                            || n.Key.StartsWith(cancelPrefix)
                            || n.Key.Contains(offerToken)))
            .ToListAsync(ct);

        if (notes.Count == 0)
        {
            return 0;
        }

        Db.UserNotifications.RemoveRange(notes);
        await Db.SaveChangesAsync(ct);
        return notes.Count;
    }

    public async Task<PriceOfferAutomationBatchResult> CloseExpiredOffersAsync(CancellationToken ct = default)
    {
        DateTime today = DateTime.Today;
        List<CompanyPriceOffer> expired = await Db.CompanyPriceOffers
            .Where(o => o.Status == CompanyPriceOfferStatus.Active
                        && o.EndsOn != null
                        && o.EndsOn.Value.Date < today)
            .OrderBy(o => o.Id)
            .Take(50)
            .ToListAsync(ct);

        int closed = 0;
        int failed = 0;
        List<string> messages = [];

        foreach (CompanyPriceOffer offer in expired)
        {
            PriceOfferOperationResult result = await CloseAsync(
                offer.ScopeNetworkId,
                offer.Id,
                restoreProfilePrices: offer.AutoCloseRestorePrices,
                unsetVip: offer.AutoCloseUnsetVip,
                actorUserId: offer.CreatedByUserId,
                actorDisplayName: "النظام (إغلاق تلقائي)",
                ct);

            if (result.Success)
            {
                closed++;
                messages.Add($"#{offer.Id} أُغلق");
            }
            else
            {
                failed++;
                messages.Add($"#{offer.Id} فشل: {result.Message}");
            }
        }

        return new PriceOfferAutomationBatchResult
        {
            ClosedCount = closed,
            FailedCount = failed,
            Messages = messages
        };
    }

    public async Task<PriceOfferOperationResult> TryApplyActiveNewSubscriberOfferAsync(
        int clientId,
        int networkId,
        string? actorUserId,
        CancellationToken ct = default)
    {
        int? companyId = await ResolveCompanyNetworkIdAsync(networkId, ct);
        if (companyId == null)
        {
            return PriceOfferOperationResult.Fail("تعذر تحديد شبكة الشركة.");
        }

        Client? client = await Db.Clients.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clientId && c.NetworkId == networkId, ct);
        if (client == null)
        {
            return PriceOfferOperationResult.Fail("المشترك غير موجود.");
        }

        DateTime today = DateTime.Today;
        CompanyPriceOffer? offer = await Db.CompanyPriceOffers
            .Where(o => o.CompanyNetworkId == companyId.Value
                        && o.Status == CompanyPriceOfferStatus.Active
                        && o.Scenario == CompanyPriceOfferScenario.NewSubscriber
                        && o.AutoApplyToNewSubscribers
                        && (o.ScopeNetworkId == networkId || o.ScopeNetworkId == companyId.Value)
                        && (o.StartsOn == null || o.StartsOn.Value.Date <= today)
                        && (o.EndsOn == null || o.EndsOn.Value.Date >= today))
            .OrderByDescending(o => o.AppliedAtUtc ?? o.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        if (offer == null)
        {
            return PriceOfferOperationResult.Fail("لا يوجد عرض اشتراك جديد نشط.");
        }

        PriceOfferScenarioTemplate? template = PriceOfferScenarioCatalog.Get(offer.Scenario);
        if (template == null)
        {
            return PriceOfferOperationResult.Fail("سيناريو العرض غير معروف.");
        }

        CompanyPriceOfferPrimaryAction action = ResolveStoredAction(template, offer);
        List<string> parts = [];
        string actor = string.IsNullOrWhiteSpace(actorUserId) ? offer.CreatedByUserId : actorUserId!;

        // temporary scope to single client for apply helpers
        string? previousIds = offer.ClientIdsJson;
        bool previousApplyAll = offer.ApplyToAllClients;
        offer.ApplyToAllClients = false;
        offer.ClientIdsJson = SerializeIds([clientId]);

        try
        {
            if (action == CompanyPriceOfferPrimaryAction.VipDiscount)
            {
                await ApplyVipAsync(offer, parts, ct);
            }
            else if (action == CompanyPriceOfferPrimaryAction.WalletTopUp)
            {
                await ApplyTopUpAsync(offer, actor, "النظام (مشترك جديد)", parts, ct);
            }
            else
            {
                return PriceOfferOperationResult.Fail("عرض الاشتراك الجديد لا يدعم هذا الإجراء.");
            }

            List<int> merged = ParseIdList(previousIds).ToList();
            if (!merged.Contains(clientId))
            {
                merged.Add(clientId);
            }

            offer.ClientIdsJson = SerializeIds(merged.Take(80).ToArray());
            offer.ApplyToAllClients = previousApplyAll;
            offer.ResultSummary = AppendSummary(offer.ResultSummary, $"تلقائي مشترك #{clientId}: {string.Join(" · ", parts)}");
            await Db.SaveChangesAsync(ct);

            return PriceOfferOperationResult.Ok(string.Join(" · ", parts), offer.Id);
        }
        catch (Exception ex)
        {
            offer.ClientIdsJson = previousIds;
            offer.ApplyToAllClients = previousApplyAll;
            return PriceOfferOperationResult.Fail(ex.Message);
        }
    }

    private async Task<PriceOfferImpactSummary> BuildImpactAsync(
        CompanyPriceOffer offer,
        IReadOnlyList<int> clientIds,
        IReadOnlyList<int> profileIds,
        CancellationToken ct)
    {
        DateTime start = (offer.AppliedAtUtc?.ToLocalTime() ?? offer.StartsOn ?? offer.CreatedAtUtc.ToLocalTime()).Date;
        DateTime endExclusive = (offer.ClosedAtUtc?.ToLocalTime().Date
                                 ?? offer.EndsOn?.Date.AddDays(1)
                                 ?? DateTime.Today.AddDays(1));

        DateTime endInclusive = endExclusive.AddDays(-1);
        bool activeWindow = offer.Status == CompanyPriceOfferStatus.Active
            && (offer.EndsOn == null || offer.EndsOn.Value.Date >= DateTime.Today);

        int newClients = await Db.Clients.AsNoTracking()
            .CountAsync(c => c.NetworkId == offer.ScopeNetworkId
                             && c.CreatedDate >= start
                             && c.CreatedDate < endExclusive, ct);

        int renewals = await Db.Clients.AsNoTracking()
            .CountAsync(c => c.NetworkId == offer.ScopeNetworkId
                             && c.LastRenewalDate != null
                             && c.LastRenewalDate >= start
                             && c.LastRenewalDate < endExclusive, ct);

        int vipAmong = 0;
        if (clientIds.Count > 0)
        {
            vipAmong = await Db.Clients.AsNoTracking()
                .CountAsync(c => c.NetworkId == offer.ScopeNetworkId
                                 && clientIds.Contains(c.Id)
                                 && c.IsVip, ct);
        }

        IQueryable<ClientTopUpTransaction> topUps = Db.ClientTopUpTransactions.AsNoTracking()
            .Where(t => t.CreatedAt >= start && t.CreatedAt < endExclusive);

        if (clientIds.Count > 0 && !offer.ApplyToAllClients)
        {
            topUps = topUps.Where(t => clientIds.Contains(t.ClientId));
        }
        else
        {
            topUps = topUps.Where(t => t.NetworkId == offer.ScopeNetworkId
                || Db.Clients.Any(c => c.Id == t.ClientId && c.NetworkId == offer.ScopeNetworkId));
        }

        int topUpCount = await topUps.CountAsync(ct);
        decimal topUpTotal = await topUps.SumAsync(t => (decimal?)t.Amount ?? 0m, ct);

        int seen = await Db.CompanyPriceOfferAcknowledgements.AsNoTracking()
            .CountAsync(a => a.OfferId == offer.Id, ct);
        int confirmed = await Db.CompanyPriceOfferAcknowledgements.AsNoTracking()
            .CountAsync(a => a.OfferId == offer.Id && a.Confirmed, ct);

        return new PriceOfferImpactSummary
        {
            WindowStart = start,
            WindowEnd = endInclusive,
            TargetedClients = offer.ApplyToAllClients ? -1 : clientIds.Count,
            NewClientsInWindow = newClients,
            RenewalsInWindow = renewals,
            VipAmongTargeted = vipAmong,
            TopUpCount = topUpCount,
            TopUpTotalSyp = topUpTotal,
            ProfilesTouched = profileIds.Count,
            IsActiveWindow = activeWindow,
            SeenByClients = seen,
            ConfirmedByClients = confirmed
        };
    }

    private async Task<PriceOfferOperationResult> ApplyInternalAsync(
        CompanyPriceOffer offer,
        string actorUserId,
        string? actorDisplayName,
        CancellationToken ct)
    {
        PriceOfferScenarioTemplate? template = PriceOfferScenarioCatalog.Get(offer.Scenario);
        if (template == null)
        {
            return PriceOfferOperationResult.Fail("سيناريو العرض غير معروف.");
        }

        CompanyPriceOfferPrimaryAction action = ResolveStoredAction(template, offer);
        List<string> parts = [];
        IReadOnlyList<int> pendingClients = ParseIdList(offer.ClientIdsJson);
        bool deferClientAction = offer.AutoApplyToNewSubscribers
            && pendingClients.Count == 0
            && !offer.ApplyToAllClients
            && action is CompanyPriceOfferPrimaryAction.VipDiscount or CompanyPriceOfferPrimaryAction.WalletTopUp;

        try
        {
            if (deferClientAction)
            {
                parts.Add("بانتظار مشتركين جدد للتطبيق التلقائي");
            }
            else
            {
                switch (action)
                {
                    case CompanyPriceOfferPrimaryAction.VipDiscount:
                        await ApplyVipAsync(offer, parts, ct);
                        break;
                    case CompanyPriceOfferPrimaryAction.WalletTopUp:
                        await ApplyTopUpAsync(offer, actorUserId, actorDisplayName, parts, ct);
                        break;
                    case CompanyPriceOfferPrimaryAction.ProfilePrice:
                        await ApplyProfilePricesAsync(offer, actorDisplayName ?? actorUserId, parts, ct);
                        break;
                    default:
                        return PriceOfferOperationResult.Fail("نوع إجراء العرض غير مدعوم.");
                }
            }

            if (offer.CreateSocialPost)
            {
                CustomerServiceSocialPost post = await socialPosts.CreateDraftAsync(new CreateSocialPostCommand
                {
                    NetworkId = offer.CompanyNetworkId,
                    Topic = offer.SocialTopic ?? template.DefaultSocialTopic,
                    Detail = offer.SocialDetail ?? template.DefaultSocialDetail,
                    Kind = SocialPostKind.Offer,
                    Platform = SocialPostPlatform.General,
                    Format = SocialPostFormat.Square1080,
                    Theme = SocialPostTheme.Light
                }, ct);
                offer.SocialPostId = post.Id;
                parts.Add($"مسودة منشور Offer #{post.Id}");
            }

            offer.Status = CompanyPriceOfferStatus.Active;
            offer.AppliedAtUtc = DateTime.UtcNow;
            offer.ResultSummary = string.Join(" · ", parts);
            await Db.SaveChangesAsync(ct);

            int notified = await NotifyClientsOfOfferAsync(offer, ct);
            if (notified > 0)
            {
                parts.Add($"إشعار {notified} مشتركاً");
                offer.ResultSummary = string.Join(" · ", parts);
                await Db.SaveChangesAsync(ct);
            }

            return PriceOfferOperationResult.Ok(
                $"تم تطبيق العرض: {offer.ResultSummary}",
                offer.Id);
        }
        catch (Exception ex)
        {
            return PriceOfferOperationResult.Fail(ex.Message);
        }
    }

    public async Task<int> EnsureClientOfferNotificationsAsync(CancellationToken ct = default)
    {
        DateTime today = DateTime.Today;
        List<CompanyPriceOffer> active = await Db.CompanyPriceOffers
            .Where(o => o.Status == CompanyPriceOfferStatus.Active
                        && (o.EndsOn == null || o.EndsOn.Value.Date >= today))
            .OrderBy(o => o.Id)
            .Take(50)
            .ToListAsync(ct);

        int total = 0;
        foreach (CompanyPriceOffer offer in active)
        {
            total += await NotifyClientsOfOfferAsync(offer, ct);
        }

        return total;
    }

    private async Task<int> NotifyClientsOfOfferAsync(CompanyPriceOffer offer, CancellationToken ct)
    {
        List<int> visibleClientIds = await ResolveVisibleClientIdsAsync(offer, ct);
        if (visibleClientIds.Count == 0)
        {
            return 0;
        }

        List<string> userIds = await Db.Users.AsNoTracking()
            .Where(u => u.ClientId != null && visibleClientIds.Contains(u.ClientId.Value))
            .Select(u => u.Id)
            .Distinct()
            .ToListAsync(ct);

        if (userIds.Count == 0)
        {
            return 0;
        }

        List<string> keys = userIds.Select(uid => BuildOfferNotificationKey(offer.Id, uid)).ToList();
        HashSet<string> existing = (await Db.UserNotifications.AsNoTracking()
                .Where(n => keys.Contains(n.Key))
                .Select(n => n.Key)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        string title = "عرض أسعار جديد متاح لك";
        string message =
            $"يتوفر عرض «{TrimForNotify(offer.Title, 80)}». افتح عروض الأسعار وأكّد المشاهدة ثم اشترك في العرض.";
        DateTime now = DateTime.Now;

        List<UserNotification> rows = [];
        foreach (string userId in userIds)
        {
            string key = BuildOfferNotificationKey(offer.Id, userId);
            if (existing.Contains(key))
            {
                continue;
            }

            rows.Add(new UserNotification
            {
                Key = key,
                UserId = userId,
                NetworkId = offer.ScopeNetworkId,
                Type = NotificationType.PriceOfferAvailable,
                Title = title,
                Message = message,
                CreatedAt = now,
                IsRead = false
            });
        }

        if (rows.Count == 0)
        {
            return 0;
        }

        const int batchSize = 400;
        int created = 0;
        for (int i = 0; i < rows.Count; i += batchSize)
        {
            List<UserNotification> batch = rows.Skip(i).Take(batchSize).ToList();
            Db.UserNotifications.AddRange(batch);
            await Db.SaveChangesAsync(ct);
            created += batch.Count;
        }

        return created;
    }

    private async Task<List<int>> ResolveVisibleClientIdsAsync(CompanyPriceOffer offer, CancellationToken ct)
    {
        CompanyPriceOfferPrimaryAction action = offer.ActionMode != 0
            ? offer.ActionMode
            : PriceOfferScenarioCatalog.Get(offer.Scenario)?.PrimaryAction
              ?? CompanyPriceOfferPrimaryAction.ProfilePrice;

        bool networkWide = offer.ApplyToAllClients
            || action == CompanyPriceOfferPrimaryAction.ProfilePrice
            || (offer.Scenario == CompanyPriceOfferScenario.NewSubscriber && offer.AutoApplyToNewSubscribers);

        List<Client> candidates;
        if (!networkWide)
        {
            IReadOnlyList<int> ids = ParseIdList(offer.ClientIdsJson);
            if (ids.Count == 0)
            {
                return [];
            }

            candidates = await Db.Clients.AsNoTracking()
                .Include(c => c.Network)
                .Where(c => ids.Contains(c.Id))
                .ToListAsync(ct);
        }
        else if (offer.ScopeNetworkId == offer.CompanyNetworkId)
        {
            candidates = await Db.Clients.AsNoTracking()
                .Include(c => c.Network)
                .Where(c => c.NetworkId == offer.CompanyNetworkId
                            || (c.Network != null && c.Network.ParentNetworkId == offer.CompanyNetworkId))
                .ToListAsync(ct);
        }
        else
        {
            candidates = await Db.Clients.AsNoTracking()
                .Include(c => c.Network)
                .Where(c => c.NetworkId == offer.ScopeNetworkId)
                .ToListAsync(ct);
        }

        return candidates
            .Where(c => ClientPriceOfferPortalService.IsVisibleToClient(offer, c))
            .Select(c => c.Id)
            .Distinct()
            .ToList();
    }

    private static string BuildOfferNotificationKey(int offerId, string userId) =>
        $"PriceOffer:{offerId}:{userId}";

    private static string TrimForNotify(string? value, int max)
    {
        string text = (value ?? string.Empty).Trim();
        if (text.Length <= max)
        {
            return text;
        }

        return text[..Math.Max(0, max - 1)] + "…";
    }

    private async Task ApplyVipAsync(CompanyPriceOffer offer, List<string> parts, CancellationToken ct)
    {
        IReadOnlyList<int> clientIds = ParseIdList(offer.ClientIdsJson);
        if (clientIds.Count == 0)
        {
            throw new InvalidOperationException("لا يوجد مشتركون لتطبيق خصم VIP.");
        }

        decimal percent = Math.Clamp(offer.DiscountPercent ?? 0m, 0m, 100m);
        BulkFreezeClientsResult result = await lifecycle.BulkSetVipAsync(
            offer.ScopeNetworkId,
            clientIds,
            isVip: true,
            note: offer.Reason,
            benefitKind: ClientVipBenefitKind.Discount,
            discountPercent: percent,
            applyBenefits: true,
            ct);

        if (!result.Success)
        {
            throw new InvalidOperationException(result.Message ?? "تعذر تطبيق خصم VIP.");
        }

        parts.Add($"VIP بنسبة {percent:0.##}% على {result.SucceededCount} مشترك");
    }

    private async Task ApplyTopUpAsync(
        CompanyPriceOffer offer,
        string actorUserId,
        string? actorDisplayName,
        List<string> parts,
        CancellationToken ct)
    {
        IReadOnlyList<int> clientIds = ParseIdList(offer.ClientIdsJson);
        bool usePercent = offer.UsePercentTopUp || offer.FixedAmountSyp is null or <= 0m;
        decimal value = usePercent
            ? Math.Clamp(offer.DiscountPercent ?? 0m, 0.01m, 100m)
            : Math.Max(0.01m, offer.FixedAmountSyp ?? 0m);

        BulkClientWalletTopUpOutcome result = await walletTopUp.BulkTopUpAsync(new BulkClientWalletTopUpCommand
        {
            NetworkId = offer.ScopeNetworkId,
            ApplyToAll = offer.ApplyToAllClients,
            ClientIds = offer.ApplyToAllClients ? null : clientIds,
            Mode = usePercent ? BulkTopUpMode.PercentOfPackage : BulkTopUpMode.Fixed,
            Value = value,
            ActorUserId = actorUserId,
            ActorDisplayName = actorDisplayName,
            ActorNetworkId = offer.CompanyNetworkId,
            SourceType = ClientTopUpSource.NetworkManager,
            Notes = offer.Reason
        }, ct);

        if (!result.IsSuccess)
        {
            throw new InvalidOperationException(result.Message);
        }

        string scopeLabel = offer.ApplyToAllClients ? "كل الشبكة" : $"{result.SucceededCount} مشترك";
        parts.Add(usePercent
            ? $"شحن {value:0.##}% من الباقة ({scopeLabel})"
            : $"شحن {value:N0} ل.س ({scopeLabel})");
    }

    private async Task ApplyProfilePricesAsync(
        CompanyPriceOffer offer,
        string changedBy,
        List<string> parts,
        CancellationToken ct)
    {
        IReadOnlyList<int> profileIds = ParseIdList(offer.ProfileIdsJson);
        List<PreviousProfilePrice> previous = await Db.Profiles
            .AsNoTracking()
            .Where(p => p.NetworkId == offer.ScopeNetworkId && profileIds.Contains(p.Id))
            .Select(p => new PreviousProfilePrice { Id = p.Id, Price = p.Price })
            .ToListAsync(ct);

        if (previous.Count == 0)
        {
            throw new InvalidOperationException("لم يُعثر على الباقات المحددة.");
        }

        int updated = 0;
        if (offer.UsePercentPriceCut)
        {
            decimal percent = Math.Clamp(offer.DiscountPercent ?? 0m, 0.01m, 100m);
            foreach (PreviousProfilePrice item in previous)
            {
                decimal newPrice = Math.Round(item.Price * (1m - (percent / 100m)), 0, MidpointRounding.AwayFromZero);
                if (newPrice < 0m)
                {
                    newPrice = 0m;
                }

                ProfileBulkPriceUpdateResult one = await profileBulkPricing.BulkSetPriceAsync(
                    offer.ScopeNetworkId,
                    [item.Id],
                    newPrice,
                    changedBy,
                    offer.Reason,
                    ct);
                if (!one.Success)
                {
                    throw new InvalidOperationException(one.Message);
                }

                updated += one.UpdatedCount;
            }

            parts.Add($"تخفيض {percent:0.##}% على {updated} باقة");
        }
        else
        {
            decimal newPrice = offer.UnifiedPriceSyp ?? 0m;
            if (newPrice < 0m)
            {
                throw new InvalidOperationException("سعر الباقة غير صالح.");
            }

            ProfileBulkPriceUpdateResult result = await profileBulkPricing.BulkSetPriceAsync(
                offer.ScopeNetworkId,
                profileIds,
                newPrice,
                changedBy,
                offer.Reason,
                ct);

            if (!result.Success)
            {
                throw new InvalidOperationException(result.Message);
            }

            updated = result.UpdatedCount;
            parts.Add($"تعيين سعر {newPrice:N0} ل.س على {updated} باقة");
        }

        offer.PreviousProfilePricesJson = JsonSerializer.Serialize(previous, JsonOptions);
    }

    private static string? ValidateCreateInputs(
        PriceOfferScenarioTemplate template,
        CompanyPriceOfferPrimaryAction action,
        PriceOfferCreateCommand command)
    {
        if (action == CompanyPriceOfferPrimaryAction.VipDiscount)
        {
            decimal percent = command.DiscountPercent ?? 0m;
            if (percent <= 0m || percent > 100m)
            {
                return "أدخل نسبة خصم VIP بين 0.01 و 100.";
            }
        }

        if (action == CompanyPriceOfferPrimaryAction.WalletTopUp)
        {
            if (command.UsePercentTopUp || command.FixedAmountSyp is null or <= 0m)
            {
                decimal percent = command.DiscountPercent ?? 0m;
                if (percent <= 0m || percent > 100m)
                {
                    return "أدخل نسبة شحن بين 0.01 و 100، أو مبلغاً ثابتاً صالحاً.";
                }
            }
            else if (command.FixedAmountSyp is <= 0m)
            {
                return "المبلغ الثابت للشحن يجب أن يكون أكبر من صفر.";
            }
        }

        if (action == CompanyPriceOfferPrimaryAction.ProfilePrice)
        {
            if (command.UsePercentPriceCut || (template.SupportsPercentPriceCut && command.UnifiedPriceSyp is null))
            {
                decimal percent = command.DiscountPercent ?? 0m;
                if (percent <= 0m || percent > 100m)
                {
                    return "أدخل نسبة تخفيض أسعار الباقات بين 0.01 و 100، أو سعراً موحّداً.";
                }
            }
            else if (command.UnifiedPriceSyp is null or < 0m)
            {
                return "أدخل السعر الترويجي للباقات (صفر أو أكبر).";
            }
        }

        return null;
    }

    private static CompanyPriceOfferPrimaryAction ResolveStoredAction(
        PriceOfferScenarioTemplate template,
        CompanyPriceOffer offer)
    {
        if (offer.ActionMode != 0)
        {
            return PriceOfferScenarioCatalog.ResolveAction(template, offer.ActionMode);
        }

        return template.PrimaryAction;
    }

    private async Task<CompanyPriceOffer?> FindScopedOfferAsync(
        int selectedNetworkId,
        int offerId,
        bool track,
        CancellationToken ct)
    {
        int? companyId = await ResolveCompanyNetworkIdAsync(selectedNetworkId, ct);
        if (companyId == null)
        {
            return null;
        }

        IQueryable<CompanyPriceOffer> q = track ? Db.CompanyPriceOffers : Db.CompanyPriceOffers.AsNoTracking();
        return await q.FirstOrDefaultAsync(
            x => x.Id == offerId && x.CompanyNetworkId == companyId.Value,
            ct);
    }

    private async Task<int?> ResolveCompanyNetworkIdAsync(int selectedNetworkId, CancellationToken ct)
    {
        Network? selected = await Db.Networks.AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == selectedNetworkId, ct);
        return selected == null ? null : selected.ParentNetworkId ?? selected.Id;
    }

    private async Task<List<PriceOfferClientOption>> LoadClientOptionsAsync(
        int networkId,
        PriceOfferClientFilterMode filter,
        int windowDays,
        int take,
        CancellationToken ct)
    {
        DateTime now = DateTime.Now;
        IQueryable<Client> query = Db.Clients.AsNoTracking().Where(c => c.NetworkId == networkId);

        query = filter switch
        {
            PriceOfferClientFilterMode.RecentCreated => query
                .Where(c => c.CreatedDate >= now.AddDays(-Math.Max(1, windowDays)))
                .OrderByDescending(c => c.CreatedDate),
            PriceOfferClientFilterMode.ExpiringSoon => query
                .Where(c => c.AccountExpirationDate != null
                            && c.AccountExpirationDate >= now
                            && c.AccountExpirationDate <= now.AddDays(Math.Max(1, windowDays)))
                .OrderBy(c => c.AccountExpirationDate),
            PriceOfferClientFilterMode.PreferVip => query
                .OrderByDescending(c => c.IsVip)
                .ThenBy(c => c.Name),
            PriceOfferClientFilterMode.PreferNonVip => query
                .OrderBy(c => c.IsVip)
                .ThenBy(c => c.Name),
            _ => query.OrderByDescending(c => c.Id)
        };

        return await query
            .Take(take)
            .Select(c => new PriceOfferClientOption
            {
                Id = c.Id,
                DisplayName = c.Name ?? c.UserName ?? ("#" + c.Id),
                ProfileName = c.Profile != null ? c.Profile.Name : null,
                AccountExpirationDate = c.AccountExpirationDate,
                CreatedDate = c.CreatedDate,
                IsVip = c.IsVip
            })
            .ToListAsync(ct);
    }

    private static IReadOnlyList<int> NormalizeIds(IReadOnlyList<int>? ids) =>
        ids == null
            ? []
            : ids.Where(x => x > 0).Distinct().Take(80).ToArray();

    private static IReadOnlyList<int> ParseIdList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            int[]? ids = JsonSerializer.Deserialize<int[]>(json, JsonOptions);
            return NormalizeIds(ids);
        }
        catch
        {
            return [];
        }
    }

    private static string? SerializeIds(IReadOnlyList<int> ids) =>
        ids.Count == 0 ? null : JsonSerializer.Serialize(ids, JsonOptions);

    private static string? TrimOrNull(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }

    private static string AppendSummary(string? current, string next) =>
        string.IsNullOrWhiteSpace(current) ? next : $"{current} | {next}";

    private sealed class PreviousProfilePrice
    {
        public int Id { get; set; }
        public decimal Price { get; set; }
    }
}
