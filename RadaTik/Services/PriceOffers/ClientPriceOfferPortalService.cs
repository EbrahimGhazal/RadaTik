using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Models;

namespace RadaTik.Services.PriceOffers;

public sealed class ClientPriceOfferPortalService(ApplicationDbContext db)
    : ApplicationServiceBase(db), IClientPriceOfferPortalService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public async Task<ClientPriceOfferPortalPage> GetVisibleOffersAsync(Client client, CancellationToken ct = default)
    {
        if (client.NetworkId <= 0)
        {
            return new ClientPriceOfferPortalPage();
        }

        Network? network = client.Network
            ?? await Db.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == client.NetworkId, ct);
        if (network == null)
        {
            return new ClientPriceOfferPortalPage();
        }

        int companyId = network.ParentNetworkId ?? network.Id;
        DateTime today = DateTime.Today;

        // Active = مطبَّق فعلياً (الأسعار/VIP قد سرت)، لذا نظهر للمشترك حتى لو StartsOn مستقبلي للتسويق.
        // EndsOn فقط يغلق الظهور في البوابة؛ الإغلاق التشغيلي يتم عبر الخدمة الخلفية.
        List<CompanyPriceOffer> active = await Db.CompanyPriceOffers
            .AsNoTracking()
            .Where(o => o.CompanyNetworkId == companyId
                        && o.Status == CompanyPriceOfferStatus.Active
                        && (o.ScopeNetworkId == client.NetworkId || o.ScopeNetworkId == companyId)
                        && (o.EndsOn == null || o.EndsOn.Value.Date >= today))
            .OrderByDescending(o => o.AppliedAtUtc ?? o.CreatedAtUtc)
            .Take(30)
            .ToListAsync(ct);

        List<CompanyPriceOffer> visible = active
            .Where(o => IsVisibleToClient(o, client))
            .ToList();

        if (visible.Count == 0)
        {
            return new ClientPriceOfferPortalPage();
        }

        int[] offerIds = visible.Select(v => v.Id).ToArray();
        Dictionary<int, CompanyPriceOfferAcknowledgement> acks = await Db.CompanyPriceOfferAcknowledgements
            .AsNoTracking()
            .Where(a => a.ClientId == client.Id && offerIds.Contains(a.OfferId))
            .ToDictionaryAsync(a => a.OfferId, ct);

        List<ClientPriceOfferCard> cards = [];
        foreach (CompanyPriceOffer offer in visible)
        {
            PriceOfferScenarioTemplate? template = PriceOfferScenarioCatalog.Get(offer.Scenario);
            if (template == null)
            {
                continue;
            }

            CompanyPriceOfferPrimaryAction action = offer.ActionMode != 0
                ? PriceOfferScenarioCatalog.ResolveAction(template, offer.ActionMode)
                : template.PrimaryAction;

            acks.TryGetValue(offer.Id, out CompanyPriceOfferAcknowledgement? ack);
            (string benefit, string howTo, string ctaLabel, string ctaAction) = BuildGuidance(offer, template, action);

            bool hasStarted = offer.StartsOn == null || offer.StartsOn.Value.Date <= today;
            bool nearExpiry = offer.EndsOn.HasValue
                && offer.EndsOn.Value.Date >= today
                && offer.EndsOn.Value.Date <= today.AddDays(3);
            bool confirmed = ack?.Confirmed == true;
            PriceOfferJoinFinanceStatus finance = ack?.JoinFinanceStatus ?? PriceOfferJoinFinanceStatus.None;
            if (finance == PriceOfferJoinFinanceStatus.None && ack?.JoinedAtUtc != null)
            {
                finance = PriceOfferJoinFinanceStatus.Charged;
            }
            else if (finance == PriceOfferJoinFinanceStatus.None && ack?.JoinScheduledAtUtc != null)
            {
                finance = PriceOfferJoinFinanceStatus.Scheduled;
            }

            bool joined = finance == PriceOfferJoinFinanceStatus.Charged || ack?.JoinedAtUtc != null;
            bool scheduled = !joined && finance is PriceOfferJoinFinanceStatus.Scheduled
                or PriceOfferJoinFinanceStatus.Activating;
            bool canJoin = confirmed && !joined && !scheduled
                && finance is PriceOfferJoinFinanceStatus.None or PriceOfferJoinFinanceStatus.Failed;
            cards.Add(new ClientPriceOfferCard
            {
                OfferId = offer.Id,
                Title = offer.Title,
                ScenarioTitleAr = template.TitleAr,
                SummaryAr = offer.SocialDetail ?? template.DefaultSocialDetail,
                BenefitAr = benefit,
                HowToBenefitAr = howTo,
                CtaLabelAr = joined
                    ? "تم الانضمام"
                    : finance == PriceOfferJoinFinanceStatus.Failed
                        ? "إعادة محاولة آمنة"
                        : scheduled
                            ? "انضمام مجدول"
                            : "انضم إلى العرض",
                CtaAction = "OfferDetails",
                StartsOn = offer.StartsOn,
                EndsOn = offer.EndsOn,
                HasStarted = hasStarted,
                IsNearExpiry = nearExpiry,
                IsConfirmed = confirmed,
                HasJoined = joined,
                HasScheduledJoin = scheduled,
                ScheduledActivateOn = ack?.ScheduledActivateOn,
                CanJoinNow = canJoin,
                ImageUrl = string.IsNullOrWhiteSpace(offer.ImagePath) ? null : offer.ImagePath,
                ConfirmedAtUtc = confirmed ? ack!.SeenAtUtc : null,
                JoinedAtUtc = ack?.JoinedAtUtc,
                QuotedAmountDue = ack?.QuotedAmountDue,
                FinanceStatus = finance,
                Scenario = offer.Scenario,
                ActionMode = action
            });
        }

        return new ClientPriceOfferPortalPage
        {
            Offers = cards,
            UnconfirmedCount = cards.Count(c => !c.IsConfirmed)
        };
    }

    public async Task<(bool Ok, string Message)> AcknowledgeAsync(
        int clientId,
        int offerId,
        string? userId,
        bool confirmed,
        CancellationToken ct = default)
    {
        if (!confirmed)
        {
            return (false, "يرجى تأكيد أنك شاهدت العرض قبل المتابعة.");
        }

        CompanyPriceOffer? offer = await Db.CompanyPriceOffers
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == offerId && o.Status == CompanyPriceOfferStatus.Active, ct);
        if (offer == null)
        {
            return (false, "العرض غير متاح حالياً.");
        }

        Client? client = await Db.Clients.AsNoTracking()
            .Include(c => c.Network)
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (client == null || !IsVisibleToClient(offer, client))
        {
            return (false, "هذا العرض غير موجّه لحسابك.");
        }

        CompanyPriceOfferAcknowledgement? row = await Db.CompanyPriceOfferAcknowledgements
            .FirstOrDefaultAsync(a => a.OfferId == offerId && a.ClientId == clientId, ct);

        if (row == null)
        {
            Db.CompanyPriceOfferAcknowledgements.Add(new CompanyPriceOfferAcknowledgement
            {
                OfferId = offerId,
                ClientId = clientId,
                SeenAtUtc = DateTime.UtcNow,
                ConfirmedByUserId = TrimUser(userId),
                Confirmed = true
            });
        }
        else
        {
            row.Confirmed = true;
            row.SeenAtUtc = DateTime.UtcNow;
            row.ConfirmedByUserId = TrimUser(userId) ?? row.ConfirmedByUserId;
        }

        if (!string.IsNullOrWhiteSpace(userId))
        {
            string notifyKey = $"PriceOffer:{offerId}:{userId}";
            List<UserNotification> notes = await Db.UserNotifications
                .Where(n => n.UserId == userId
                            && n.Type == NotificationType.PriceOfferAvailable
                            && n.Key == notifyKey
                            && !n.IsRead)
                .ToListAsync(ct);
            foreach (UserNotification note in notes)
            {
                note.IsRead = true;
                note.ReadAt = DateTime.Now;
            }
        }

        await Db.SaveChangesAsync(ct);
        return (true, "تم تأكيد مشاهدة العرض. الآن اضغط «اشترك في العرض» وأكمل الخطوة التالية.");
    }

    public static bool IsVisibleToClient(CompanyPriceOffer offer, Client client)
    {
        if (offer.ApplyToAllClients)
        {
            return true;
        }

        CompanyPriceOfferPrimaryAction action = offer.ActionMode != 0
            ? offer.ActionMode
            : PriceOfferScenarioCatalog.Get(offer.Scenario)?.PrimaryAction
              ?? CompanyPriceOfferPrimaryAction.ProfilePrice;

        // عروض الأسعار على الباقات تهم كل مشتركي الشبكة
        if (action == CompanyPriceOfferPrimaryAction.ProfilePrice)
        {
            return true;
        }

        // حملة اشتراك جديد: تظهر للجميع أثناء الحملة ليعلموا بالعرض
        if (offer.Scenario == CompanyPriceOfferScenario.NewSubscriber && offer.AutoApplyToNewSubscribers)
        {
            return true;
        }

        // تعويض عطل على كل الشبكة
        if (offer.Scenario == CompanyPriceOfferScenario.OutageCompensation && offer.ApplyToAllClients)
        {
            return true;
        }

        HashSet<int> ids = ParseIds(offer.ClientIdsJson);
        return ids.Contains(client.Id);
    }

    private static (string Benefit, string HowTo, string CtaLabel, string CtaAction) BuildGuidance(
        CompanyPriceOffer offer,
        PriceOfferScenarioTemplate template,
        CompanyPriceOfferPrimaryAction action)
    {
        string valuePart = FormatValue(offer, action);

        return action switch
        {
            CompanyPriceOfferPrimaryAction.VipDiscount => (
                $"خصم VIP {valuePart} على تجديد اشتراكك خلال فترة العرض.",
                "افتح بطاقة العرض → أكّد المشاهدة → انضم إلى العرض ليُخصم مبلغ التجديد المخفّض من محفظتك ويُمدَّد اشتراكك.",
                "انضم إلى العرض",
                "OfferDetails"),

            CompanyPriceOfferPrimaryAction.WalletTopUp => (
                offer.Scenario == CompanyPriceOfferScenario.OutageCompensation
                    ? $"تعويض رصيد {valuePart} ضمن العرض."
                    : $"رصيد ترويجي {valuePart} مرتبط بهذا العرض.",
                offer.Scenario == CompanyPriceOfferScenario.EarlyRenewal
                    ? "افتح العرض → أكّد المشاهدة → انضم الآن ليُخصم مبلغ التجديد من المحفظة قبل انتهاء الاشتراك."
                    : "افتح العرض → أكّد المشاهدة → انضم إن كان التجديد مطلوباً، أو راجع رصيدك بعد الشحن الترويجي.",
                "انضم إلى العرض",
                "OfferDetails"),

            CompanyPriceOfferPrimaryAction.ProfilePrice => (
                $"أسعار باقات مخفّضة {valuePart} خلال الحملة.",
                "افتح بطاقة العرض → أكّد المشاهدة → انضم إلى العرض ليُخصم سعر الباقة الترويجي من محفظتك ويُمدَّد اشتراكك شهراً.",
                "انضم إلى العرض",
                "OfferDetails"),

            _ => (
                template.GoalAr,
                "افتح تفاصيل العرض واتبع زر الانضمام أو تواصل مع الدعم.",
                "تفاصيل العرض",
                "OfferDetails")
        };
    }

    private static string FormatValue(CompanyPriceOffer offer, CompanyPriceOfferPrimaryAction action)
    {
        if (action == CompanyPriceOfferPrimaryAction.ProfilePrice)
        {
            if (offer.UsePercentPriceCut && offer.DiscountPercent is > 0)
            {
                return $"(تخفيض {offer.DiscountPercent:0.##}%)";
            }

            if (offer.UnifiedPriceSyp is >= 0)
            {
                return $"(سعر ترويجي {offer.UnifiedPriceSyp:N0} ل.س)";
            }
        }

        if (offer.UsePercentTopUp || action != CompanyPriceOfferPrimaryAction.ProfilePrice)
        {
            if (offer.DiscountPercent is > 0)
            {
                return $"({offer.DiscountPercent:0.##}%)";
            }
        }

        if (offer.FixedAmountSyp is > 0)
        {
            return $"({offer.FixedAmountSyp:N0} ل.س)";
        }

        return string.Empty;
    }

    private static HashSet<int> ParseIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            int[]? ids = JsonSerializer.Deserialize<int[]>(json, JsonOptions);
            return ids?.Where(x => x > 0).ToHashSet() ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static string? TrimUser(string? userId) =>
        string.IsNullOrWhiteSpace(userId) ? null : (userId.Length > 200 ? userId[..200] : userId);
}
