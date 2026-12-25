using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Clients;

namespace RadaTik.Services.PriceOffers;

public sealed class ClientPriceOfferJoinResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = string.Empty;
    public bool RedirectToTopUp { get; init; }
    public bool RedirectToMaintenance { get; init; }
    public bool Scheduled { get; init; }

    public static ClientPriceOfferJoinResult Fail(string message, bool topUp = false, bool maintenance = false) =>
        new() { Ok = false, Message = message, RedirectToTopUp = topUp, RedirectToMaintenance = maintenance };

    public static ClientPriceOfferJoinResult Success(string message, bool scheduled = false) =>
        new() { Ok = true, Message = message, Scheduled = scheduled };
}

public sealed class ClientPriceOfferEnrollmentNotice
{
    public int OfferId { get; init; }
    public string OfferTitle { get; init; } = string.Empty;
    public PriceOfferJoinFinanceStatus FinanceStatus { get; init; }
    public bool IsJoined { get; init; }
    public bool IsScheduled { get; init; }
    public string StatusLabelAr { get; init; } = string.Empty;
    public string MessageAr { get; init; } = string.Empty;
}

public sealed class ClientPriceOfferCollectionPointFulfillResult
{
    public bool Changed { get; init; }
    public bool AlreadyJoined { get; init; }
    public bool Fulfilled { get; init; }
    public string? OfferTitle { get; init; }
    public string? NoticeMessageAr { get; init; }

    public static ClientPriceOfferCollectionPointFulfillResult None() => new();
}

public interface IClientPriceOfferJoinService
{
    Task<ClientPriceOfferDetailPage?> GetDetailAsync(Client client, int offerId, CancellationToken ct = default);

    Task<ClientPriceOfferJoinResult> JoinAsync(
        int clientId,
        int offerId,
        string actorUserId,
        CancellationToken ct = default);

    /// <summary>يلغي حجز الانضمام غير المدفوع من طرف المشترك (لا يمسّ Charged).</summary>
    Task<ClientPriceOfferJoinResult> CancelScheduledJoinAsync(
        int clientId,
        int offerId,
        string actorUserId,
        CancellationToken ct = default);

    /// <summary>يفعّل الحجوزات المستحقة عند بداية العرض وتوفّر الرصيد، ويلغي المنتهية.</summary>
    Task<int> ProcessScheduledJoinsAsync(CancellationToken ct = default);

    /// <summary>أحدث انضمام/حجز عرض شركة للمشترك (لعرض نقطة التحصيل).</summary>
    Task<ClientPriceOfferEnrollmentNotice?> GetActiveEnrollmentAsync(int clientId, CancellationToken ct = default);

    Task<IReadOnlyDictionary<int, ClientPriceOfferEnrollmentNotice>> GetActiveEnrollmentsAsync(
        IEnumerable<int> clientIds,
        CancellationToken ct = default);

    /// <summary>
    /// بعد تجديد ناجح من نقطة التحصيل: يكمّل الحجز المجدول دون خصم محفظة المشترك
    /// (الدفع تم عبر النقطة)، ويُرجع نص إعلام للنقطة.
    /// </summary>
    Task<ClientPriceOfferCollectionPointFulfillResult> FulfillViaCollectionPointRenewalAsync(
        int clientId,
        string collectionPointPaymentReference,
        CancellationToken ct = default);
}

public sealed class ClientPriceOfferDetailPage
{
    public required ClientPriceOfferCard Card { get; init; }
    public string PhaseAr { get; init; } = string.Empty;
    public string PhaseHintAr { get; init; } = string.Empty;
    public bool CanJoin { get; init; }
    public bool CanCancelSchedule { get; init; }
    public bool AlreadyJoined { get; init; }
    public bool IsScheduled { get; init; }
    public bool IsFailed { get; init; }
    public bool IsCancelled { get; init; }
    public decimal WalletBalance { get; init; }
    public decimal? AmountDue { get; init; }
    public decimal? QuotedAmountDue { get; init; }
    public decimal? BasePrice { get; init; }
    public decimal? VatAmount { get; init; }
    public PricingCurrency Currency { get; init; } = PricingCurrency.SYP_New;
    public bool InsufficientBalance { get; init; }
    public string AmountLabelAr { get; init; } = string.Empty;
    public string? LastActivationError { get; init; }
    public PriceOfferJoinFinanceStatus FinanceStatus { get; init; }
}

public sealed class ClientPriceOfferJoinService(
    ApplicationDbContext db,
    IClientPriceOfferPortalService portal,
    IClientPortalSelfRenewOrchestrator selfRenew,
    IClientVipPolicyService vipPolicy,
    IClientMikroTikLifecycleService lifecycle)
    : ApplicationServiceBase(db), IClientPriceOfferJoinService
{
    private static readonly TimeSpan ActivatingTimeout = TimeSpan.FromMinutes(15);

    public async Task<ClientPriceOfferEnrollmentNotice?> GetActiveEnrollmentAsync(
        int clientId,
        CancellationToken ct = default)
    {
        IReadOnlyDictionary<int, ClientPriceOfferEnrollmentNotice> map =
            await GetActiveEnrollmentsAsync([clientId], ct);
        return map.TryGetValue(clientId, out ClientPriceOfferEnrollmentNotice? notice) ? notice : null;
    }

    public async Task<IReadOnlyDictionary<int, ClientPriceOfferEnrollmentNotice>> GetActiveEnrollmentsAsync(
        IEnumerable<int> clientIds,
        CancellationToken ct = default)
    {
        List<int> ids = clientIds.Distinct().Where(id => id > 0).ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<int, ClientPriceOfferEnrollmentNotice>();
        }

        DateTime today = DateTime.Today;
        List<CompanyPriceOfferAcknowledgement> rows = await Db.CompanyPriceOfferAcknowledgements
            .AsNoTracking()
            .Include(a => a.Offer)
            .Where(a => ids.Contains(a.ClientId)
                && a.Offer != null
                && a.Offer.Status == CompanyPriceOfferStatus.Active
                && (a.Offer.EndsOn == null || a.Offer.EndsOn.Value.Date >= today)
                && (a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Charged
                    || a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Scheduled
                    || a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Activating
                    || a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Failed
                    || a.JoinedAtUtc != null
                    || a.JoinScheduledAtUtc != null))
            .OrderByDescending(a => a.JoinedAtUtc ?? a.JoinScheduledAtUtc ?? a.SeenAtUtc)
            .ToListAsync(ct);

        Dictionary<int, ClientPriceOfferEnrollmentNotice> result = new();
        foreach (CompanyPriceOfferAcknowledgement ack in rows)
        {
            if (result.ContainsKey(ack.ClientId) || ack.Offer == null)
            {
                continue;
            }

            ClientPriceOfferEnrollmentNotice? notice = ToEnrollmentNotice(ack);
            if (notice != null)
            {
                result[ack.ClientId] = notice;
            }
        }

        return result;
    }

    public async Task<ClientPriceOfferCollectionPointFulfillResult> FulfillViaCollectionPointRenewalAsync(
        int clientId,
        string collectionPointPaymentReference,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(collectionPointPaymentReference))
        {
            return ClientPriceOfferCollectionPointFulfillResult.None();
        }

        DateTime today = DateTime.Today;
        List<CompanyPriceOfferAcknowledgement> candidates = await Db.CompanyPriceOfferAcknowledgements
            .Include(a => a.Offer)
            .Where(a => a.ClientId == clientId
                && a.Offer != null
                && (a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Charged
                    || a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Scheduled
                    || a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Activating
                    || a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Failed
                    || a.JoinedAtUtc != null
                    || a.JoinScheduledAtUtc != null))
            .OrderByDescending(a => a.JoinedAtUtc ?? a.JoinScheduledAtUtc ?? a.SeenAtUtc)
            .ToListAsync(ct);

        CompanyPriceOfferAcknowledgement? ack = candidates.FirstOrDefault();
        if (ack?.Offer == null)
        {
            return ClientPriceOfferCollectionPointFulfillResult.None();
        }

        CompanyPriceOffer offer = ack.Offer;
        string title = offer.Title ?? $"عرض #{offer.Id}";

        if (ack.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Charged || ack.JoinedAtUtc != null)
        {
            return new ClientPriceOfferCollectionPointFulfillResult
            {
                AlreadyJoined = true,
                OfferTitle = title,
                NoticeMessageAr = $"المشترك منضم مسبقاً لعرض الشركة «{title}»."
            };
        }

        if (offer.Status != CompanyPriceOfferStatus.Active
            || (offer.EndsOn.HasValue && offer.EndsOn.Value.Date < today))
        {
            await MarkCancelledAsync(ack.Id, "أُلغي الحجز لأن العرض غير نشط عند تجديد نقطة التحصيل.", ct);
            return new ClientPriceOfferCollectionPointFulfillResult
            {
                Changed = true,
                OfferTitle = title,
                NoticeMessageAr = $"أُلغي حجز عرض الشركة «{title}» لأن العرض لم يعد نشطاً."
            };
        }

        if (ack.JoinFinanceStatus is not (
            PriceOfferJoinFinanceStatus.Scheduled
            or PriceOfferJoinFinanceStatus.Activating
            or PriceOfferJoinFinanceStatus.Failed)
            && ack.JoinScheduledAtUtc == null)
        {
            return ClientPriceOfferCollectionPointFulfillResult.None();
        }

        Client? client = await Db.Clients
            .Include(c => c.Profile)
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (client == null)
        {
            return ClientPriceOfferCollectionPointFulfillResult.None();
        }

        // التجديد دفع عبر نقطة التحصيل — لا خصم محفظة المشترك؛ نثبت الانضمام بالمرجع فقط.
        string payRef = collectionPointPaymentReference.Trim();
        if (payRef.Length > 80)
        {
            payRef = payRef[..80];
        }

        await TryApplyVipAfterPaymentAsync(offer, client, ct);
        await MarkChargedAsync(ack, payRef, ct);

        return new ClientPriceOfferCollectionPointFulfillResult
        {
            Changed = true,
            Fulfilled = true,
            OfferTitle = title,
            NoticeMessageAr =
                $"انضم المشترك لعرض الشركة «{title}» عبر تجديد نقطة التحصيل (بدون خصم محفظة المشترك)."
        };
    }

    private static ClientPriceOfferEnrollmentNotice? ToEnrollmentNotice(CompanyPriceOfferAcknowledgement ack)
    {
        if (ack.Offer == null)
        {
            return null;
        }

        PriceOfferJoinFinanceStatus finance = ack.JoinFinanceStatus;
        if (finance == PriceOfferJoinFinanceStatus.None && ack.JoinedAtUtc != null)
        {
            finance = PriceOfferJoinFinanceStatus.Charged;
        }
        else if (finance == PriceOfferJoinFinanceStatus.None && ack.JoinScheduledAtUtc != null)
        {
            finance = PriceOfferJoinFinanceStatus.Scheduled;
        }

        bool joined = finance == PriceOfferJoinFinanceStatus.Charged || ack.JoinedAtUtc != null;
        bool scheduled = !joined
            && finance is PriceOfferJoinFinanceStatus.Scheduled or PriceOfferJoinFinanceStatus.Activating;
        bool failed = finance == PriceOfferJoinFinanceStatus.Failed;
        if (!joined && !scheduled && !failed)
        {
            return null;
        }

        string title = ack.Offer.Title ?? $"عرض #{ack.OfferId}";
        string label = joined
            ? "منضم لعرض الشركة"
            : scheduled
                ? "حجز عرض شركة"
                : "تعذر تفعيل عرض";
        string message = joined
            ? $"المشترك منضم لعرض الشركة «{title}»."
            : scheduled
                ? $"المشترك حجز الانضمام لعرض الشركة «{title}» — سيُكمَل عند التجديد أو توفّر الرصيد."
                : $"تعذر تفعيل عرض الشركة «{title}» سابقاً؛ التجديد من النقطة يُكمِل الانضمام دون خصم محفظة.";

        return new ClientPriceOfferEnrollmentNotice
        {
            OfferId = ack.OfferId,
            OfferTitle = title,
            FinanceStatus = finance,
            IsJoined = joined,
            IsScheduled = scheduled,
            StatusLabelAr = label,
            MessageAr = message
        };
    }

    public async Task<ClientPriceOfferDetailPage?> GetDetailAsync(
        Client client,
        int offerId,
        CancellationToken ct = default)
    {
        ClientPriceOfferPortalPage page = await portal.GetVisibleOffersAsync(client, ct);
        ClientPriceOfferCard? card = page.Offers.FirstOrDefault(o => o.OfferId == offerId);
        if (card == null)
        {
            return null;
        }

        CompanyPriceOffer? offer = await Db.CompanyPriceOffers.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == offerId, ct);
        if (offer == null)
        {
            return null;
        }

        (decimal offerAmount, PricingCurrency offerCurrency, decimal? basePrice, decimal? vatAmount) =
            await ResolveJoinAmountDueAsync(offer, client, ct);

        CompanyPriceOfferAcknowledgement? ack = await Db.CompanyPriceOfferAcknowledgements
            .FirstOrDefaultAsync(a => a.OfferId == offerId && a.ClientId == client.Id, ct);

        if (ack != null)
        {
            await TryCorrectOpenQuoteAsync(ack, offer, client, ct);
        }

        PriceOfferJoinFinanceStatus finance = ack?.JoinFinanceStatus
            ?? (card.HasJoined
                ? PriceOfferJoinFinanceStatus.Charged
                : card.HasScheduledJoin
                    ? PriceOfferJoinFinanceStatus.Scheduled
                    : PriceOfferJoinFinanceStatus.None);

        decimal displayDue = ack?.QuotedAmountDue is > 0 ? ack.QuotedAmountDue.Value : offerAmount;
        PricingCurrency displayCurrency = ack?.QuotedCurrency ?? offerCurrency;
        bool alreadyJoined = finance == PriceOfferJoinFinanceStatus.Charged || card.HasJoined;
        bool scheduled = finance == PriceOfferJoinFinanceStatus.Scheduled || finance == PriceOfferJoinFinanceStatus.Activating;
        bool failed = finance == PriceOfferJoinFinanceStatus.Failed;
        bool cancelled = finance == PriceOfferJoinFinanceStatus.Cancelled;
        bool insufficient = displayDue > 0 && client.Balance < displayDue;
        bool canJoin = card.IsConfirmed
            && !alreadyJoined
            && !scheduled
            && displayDue > 0
            && (finance is PriceOfferJoinFinanceStatus.None
                or PriceOfferJoinFinanceStatus.Failed
                or PriceOfferJoinFinanceStatus.Cancelled);

        bool canCancelSchedule = !alreadyJoined
            && !cancelled
            && (scheduled || failed
                || (ack?.JoinScheduledAtUtc != null
                    && finance != PriceOfferJoinFinanceStatus.Charged));

        (string phase, string hint) = ResolvePhase(card, finance, insufficient, ack);

        return new ClientPriceOfferDetailPage
        {
            Card = card,
            PhaseAr = phase,
            PhaseHintAr = hint,
            CanJoin = canJoin,
            CanCancelSchedule = canCancelSchedule,
            AlreadyJoined = alreadyJoined,
            IsScheduled = scheduled,
            IsFailed = failed,
            IsCancelled = cancelled,
            WalletBalance = client.Balance,
            AmountDue = displayDue > 0 ? displayDue : null,
            QuotedAmountDue = ack?.QuotedAmountDue,
            BasePrice = basePrice is > 0 ? basePrice : null,
            VatAmount = vatAmount >= 0 ? vatAmount : null,
            Currency = displayCurrency,
            InsufficientBalance = insufficient,
            AmountLabelAr = displayDue > 0
                ? $"المبلغ الملتقط/المطلوب (سعر العرض): {CurrencyHelper.FormatAmount(displayDue, displayCurrency)}"
                : "لا يوجد مبلغ محدد لهذا العرض حالياً.",
            LastActivationError = ack?.LastActivationError,
            FinanceStatus = finance
        };
    }

    public async Task<ClientPriceOfferJoinResult> JoinAsync(
        int clientId,
        int offerId,
        string actorUserId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(actorUserId))
        {
            return ClientPriceOfferJoinResult.Fail("يرجى تسجيل الدخول.");
        }

        Client? client = await Db.Clients.AsNoTracking()
            .Include(c => c.Network)
            .Include(c => c.Profile)
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (client == null)
        {
            return ClientPriceOfferJoinResult.Fail("لم يتم العثور على الحساب.");
        }

        CompanyPriceOffer? offer = await Db.CompanyPriceOffers.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == offerId && o.Status == CompanyPriceOfferStatus.Active, ct);
        if (offer == null || !ClientPriceOfferPortalService.IsVisibleToClient(offer, client))
        {
            return ClientPriceOfferJoinResult.Fail("هذا العرض غير متاح لحسابك.");
        }

        DateTime today = DateTime.Today;
        if (offer.EndsOn.HasValue && offer.EndsOn.Value.Date < today)
        {
            return ClientPriceOfferJoinResult.Fail("انتهت مدة هذا العرض.");
        }

        CompanyPriceOfferAcknowledgement? ack = await Db.CompanyPriceOfferAcknowledgements
            .FirstOrDefaultAsync(a => a.OfferId == offerId && a.ClientId == clientId, ct);

        if (ack == null || !ack.Confirmed)
        {
            return ClientPriceOfferJoinResult.Fail("يرجى تأكيد مشاهدة العرض أولاً قبل الانضمام.");
        }

        if (ack.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Charged || ack.JoinedAtUtc != null)
        {
            return ClientPriceOfferJoinResult.Fail("سبق أن انضممت لهذا العرض وتم خصم المبلغ.");
        }

        if (ack.JoinFinanceStatus is PriceOfferJoinFinanceStatus.Scheduled or PriceOfferJoinFinanceStatus.Activating
            || (ack.JoinScheduledAtUtc != null && ack.JoinFinanceStatus != PriceOfferJoinFinanceStatus.Failed))
        {
            await TryCorrectOpenQuoteAsync(ack, offer, client, ct);
            DateTime when = ack.ScheduledActivateOn?.Date ?? offer.StartsOn?.Date ?? today;
            string amountNote = ack.QuotedAmountDue is > 0
                ? $" المبلغ الملتقط: {CurrencyHelper.FormatAmount(ack.QuotedAmountDue.Value, ack.QuotedCurrency ?? client.AccountCurrency)}."
                : string.Empty;
            return ClientPriceOfferJoinResult.Success(
                $"انضمامك مجدول مسبقاً.{amountNote} سيتم تفعيل العرض وخصم المبلغ الملتقط عند توفر الرصيد وبدء الحملة (من {when:yyyy-MM-dd}).",
                scheduled: true);
        }

        // بعد إلغاء ذاتي/إداري غير مدفوع: يُسمح بإعادة الانضمام من جديد
        if (ack.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Cancelled)
        {
            ack.JoinFinanceStatus = PriceOfferJoinFinanceStatus.None;
            ack.JoinScheduledAtUtc = null;
            ack.ScheduledActivateOn = null;
            ack.QuotedAmountDue = null;
            ack.QuotedCurrency = null;
            ack.QuotedAtUtc = null;
            ack.LastActivationError = null;
            ack.JoinedAtUtc = null;
            ack.JoinPaymentReference = null;
        }

        (decimal amountDue, PricingCurrency quoteCurrency, decimal? _, decimal? __) =
            await ResolveJoinAmountDueAsync(offer, client, ct);
        if (amountDue <= 0)
        {
            return ClientPriceOfferJoinResult.Fail("لا يوجد سعر محدد لهذا العرض. يرجى التواصل مع الإدارة.");
        }

        // لقطة مالية عند أول انضمام/حجز — سعر العرض الترويجي وليس سعر الباقة الحالية وحدها
        if (ack.QuotedAmountDue is null or <= 0)
        {
            ack.QuotedAmountDue = amountDue;
            ack.QuotedCurrency = quoteCurrency;
            ack.QuotedAtUtc = DateTime.UtcNow;
        }

        bool hasStarted = offer.StartsOn == null || offer.StartsOn.Value.Date <= today;
        bool hasBalance = client.Balance >= ack.QuotedAmountDue.Value;
        DateTime activateOn = offer.StartsOn?.Date ?? today;

        if (!hasStarted || !hasBalance)
        {
            ack.JoinScheduledAtUtc = DateTime.UtcNow;
            ack.ScheduledActivateOn = activateOn;
            ack.JoinFinanceStatus = PriceOfferJoinFinanceStatus.Scheduled;
            ack.ConfirmedByUserId = TrimUser(actorUserId);
            ack.LastActivationError = null;
            await Db.SaveChangesAsync(ct);

            if (!hasStarted && !hasBalance)
            {
                return ClientPriceOfferJoinResult.Success(
                    $"تم حجز انضمامك بالمبلغ الملتقط {CurrencyHelper.FormatAmount(ack.QuotedAmountDue.Value, ack.QuotedCurrency ?? client.AccountCurrency)}. العرض يبدأ {activateOn:yyyy-MM-dd} — عند البداية وتوفّر الرصيد يُخصم المبلغ تلقائياً مرة واحدة.",
                    scheduled: true);
            }

            if (!hasStarted)
            {
                return ClientPriceOfferJoinResult.Success(
                    $"تم حجز انضمامك. سيُخصم المبلغ الملتقط تلقائياً عند بداية الحملة في {activateOn:yyyy-MM-dd}.",
                    scheduled: true);
            }

            return ClientPriceOfferJoinResult.Success(
                $"تم حجز انضمامك رغم عدم كفاية الرصيد. المطلوب {CurrencyHelper.FormatAmount(ack.QuotedAmountDue.Value, ack.QuotedCurrency ?? client.AccountCurrency)}. عند الشحن سيُفعَّل العرض تلقائياً دون خصم مزدوج.",
                scheduled: true);
        }

        return await ActivateJoinAtomicAsync(ack.Id, offer.Id, actorUserId, ct);
    }

    public async Task<ClientPriceOfferJoinResult> CancelScheduledJoinAsync(
        int clientId,
        int offerId,
        string actorUserId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(actorUserId))
        {
            return ClientPriceOfferJoinResult.Fail("يرجى تسجيل الدخول.");
        }

        CompanyPriceOfferAcknowledgement? ack = await Db.CompanyPriceOfferAcknowledgements
            .FirstOrDefaultAsync(a => a.OfferId == offerId && a.ClientId == clientId, ct);
        if (ack == null)
        {
            return ClientPriceOfferJoinResult.Fail("لا يوجد حجز انضمام لهذا العرض.");
        }

        if (ack.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Charged || ack.JoinedAtUtc != null)
        {
            return ClientPriceOfferJoinResult.Fail(
                "تم خصم المبلغ مسبقاً. لا يمكن إلغاء الانضمام من البوابة؛ تواصل مع الشركة للتسوية إن لزم.");
        }

        if (ack.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Cancelled)
        {
            return ClientPriceOfferJoinResult.Success("حجز الانضمام ملغى مسبقاً. لم يُخصم أي مبلغ.");
        }

        if (ack.JoinFinanceStatus is not (
                PriceOfferJoinFinanceStatus.Scheduled
                or PriceOfferJoinFinanceStatus.Failed
                or PriceOfferJoinFinanceStatus.Activating)
            && ack.JoinScheduledAtUtc == null)
        {
            return ClientPriceOfferJoinResult.Fail("لا يوجد حجز مجدول يمكن إلغاؤه.");
        }

        ack.JoinFinanceStatus = PriceOfferJoinFinanceStatus.Cancelled;
        ack.LastActivationError = "ألغى المشترك حجز الانضمام قبل الخصم.";
        ack.LastActivationAttemptUtc = DateTime.UtcNow;
        ack.ConfirmedByUserId = TrimUser(actorUserId) ?? ack.ConfirmedByUserId;
        await Db.SaveChangesAsync(ct);

        return ClientPriceOfferJoinResult.Success(
            "تم إلغاء حجز انضمامك. لم يُخصم أي مبلغ. يمكنك الانضمام مجدداً لاحقاً إن بقي العرض متاحاً.");
    }

    public async Task<int> ProcessScheduledJoinsAsync(CancellationToken ct = default)
    {
        DateTime today = DateTime.Today;
        DateTime activatingStaleBefore = DateTime.UtcNow.Subtract(ActivatingTimeout);

        var pending = await Db.CompanyPriceOfferAcknowledgements
            .AsNoTracking()
            .Where(a => a.JoinedAtUtc == null
                        && a.Confirmed
                        && (
                            a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Scheduled
                            || a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Failed
                            || (a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Activating
                                && a.LastActivationAttemptUtc != null
                                && a.LastActivationAttemptUtc < activatingStaleBefore)
                            || (a.JoinFinanceStatus == PriceOfferJoinFinanceStatus.None
                                && a.JoinScheduledAtUtc != null)
                        )
                        && (a.ScheduledActivateOn == null || a.ScheduledActivateOn.Value.Date <= today))
            .OrderBy(a => a.JoinScheduledAtUtc)
            .Take(100)
            .Select(a => new
            {
                a.Id,
                a.OfferId,
                a.ClientId,
                a.ConfirmedByUserId
            })
            .ToListAsync(ct);

        int activated = 0;
        foreach (var row in pending)
        {
            CompanyPriceOffer? offer = await Db.CompanyPriceOffers.AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == row.OfferId, ct);
            if (offer == null)
            {
                await MarkCancelledAsync(row.Id, "العرض غير موجود.", ct);
                continue;
            }

            if (offer.Status != CompanyPriceOfferStatus.Active
                || (offer.EndsOn.HasValue && offer.EndsOn.Value.Date < today))
            {
                await MarkCancelledAsync(row.Id, "أُلغي الحجز لأن العرض أُغلق أو انتهت مدته.", ct);
                await TryNotifyCancellationAsync(row.ClientId, offer, ct);
                continue;
            }

            if (offer.StartsOn.HasValue && offer.StartsOn.Value.Date > today)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(row.ConfirmedByUserId))
            {
                await MarkFailedAsync(row.Id, "تعذر التفعيل: لا يوجد مستخدم بوابة مرتبط بالحجز.", ct);
                continue;
            }

            ClientPriceOfferJoinResult result = await ActivateJoinAtomicAsync(
                row.Id,
                offer.Id,
                row.ConfirmedByUserId!,
                ct);
            if (result.Ok && !result.Scheduled)
            {
                activated++;
            }
        }

        return activated;
    }

    private async Task<ClientPriceOfferJoinResult> ActivateJoinAtomicAsync(
        int ackId,
        int offerId,
        string actorUserId,
        CancellationToken ct)
    {
        CompanyPriceOfferAcknowledgement? ack = await Db.CompanyPriceOfferAcknowledgements
            .FirstOrDefaultAsync(a => a.Id == ackId, ct);
        if (ack == null)
        {
            return ClientPriceOfferJoinResult.Fail("تعذر العثور على سجل الانضمام.");
        }

        if (Db.Database.IsRelational())
        {
            await Db.Database.ExecuteSqlRawAsync(
                "SELECT 1 FROM [CompanyPriceOfferAcknowledgements] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0}",
                ackId);
            await Db.Entry(ack).ReloadAsync(ct);
        }

        if (ack.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Charged || ack.JoinedAtUtc != null)
        {
            return ClientPriceOfferJoinResult.Success("سبق تفعيل العرض وخصم المبلغ.");
        }

        string paymentRef = BuildOfferJoinReference(offerId, ack.Id);
        PaymentTransaction? existingPay = await Db.PaymentTransactions.AsNoTracking()
            .FirstOrDefaultAsync(p => p.ReferenceNumber == paymentRef && p.ClientId == ack.ClientId, ct);
        if (existingPay != null)
        {
            await MarkChargedAsync(ack, existingPay.ReferenceNumber ?? paymentRef, ct);
            return ClientPriceOfferJoinResult.Success(
                "تم تأكيد الانضمام من قيد دفع سابق بنفس المرجع. لم يُخصم مبلغ إضافي.");
        }

        CompanyPriceOffer? offer = await Db.CompanyPriceOffers.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == offerId, ct);
        if (offer == null || offer.Status != CompanyPriceOfferStatus.Active)
        {
            await MarkCancelledAsync(ack.Id, "العرض غير نشط.", ct);
            return ClientPriceOfferJoinResult.Fail("العرض غير نشط حالياً.");
        }

        DateTime today = DateTime.Today;
        if (offer.EndsOn.HasValue && offer.EndsOn.Value.Date < today)
        {
            await MarkCancelledAsync(ack.Id, "انتهت مدة العرض.", ct);
            return ClientPriceOfferJoinResult.Fail("انتهت مدة هذا العرض.");
        }

        if (offer.StartsOn.HasValue && offer.StartsOn.Value.Date > today)
        {
            ack.JoinFinanceStatus = PriceOfferJoinFinanceStatus.Scheduled;
            ack.ScheduledActivateOn ??= offer.StartsOn.Value.Date;
            await Db.SaveChangesAsync(ct);
            return ClientPriceOfferJoinResult.Success(
                $"العرض لم يبدأ بعد. يبقى الحجز حتى {offer.StartsOn:yyyy-MM-dd}.",
                scheduled: true);
        }

        Client? client = await Db.Clients.AsNoTracking()
            .Include(c => c.Profile)
            .FirstOrDefaultAsync(c => c.Id == ack.ClientId, ct);
        if (client == null)
        {
            return ClientPriceOfferJoinResult.Fail("لم يتم العثور على الحساب.");
        }

        // صحّح فقط إن وُجد سعر عرض صريح؛ اللقطة المجمّدة تبقى إن لم يوجد
        await TryCorrectOpenQuoteAsync(ack, offer, client, ct);

        if (ack.QuotedAmountDue is null or <= 0)
        {
            (decimal priced, PricingCurrency quoteCurrency, decimal? _, decimal? __) =
                await ResolveJoinAmountDueAsync(offer, client, ct);
            if (priced <= 0)
            {
                await MarkFailedAsync(ack.Id, "لا يوجد سعر صالح للخصم.", ct);
                return ClientPriceOfferJoinResult.Fail("لا يوجد سعر محدد لهذا العرض.");
            }

            ack.QuotedAmountDue = priced;
            ack.QuotedCurrency = quoteCurrency;
            ack.QuotedAtUtc = DateTime.UtcNow;
        }

        decimal amountDue = ack.QuotedAmountDue.Value;
        if (client.Balance < amountDue)
        {
            ack.JoinFinanceStatus = PriceOfferJoinFinanceStatus.Scheduled;
            ack.LastActivationError = "رصيد غير كافٍ للتفعيل.";
            await Db.SaveChangesAsync(ct);
            return ClientPriceOfferJoinResult.Success(
                $"الحجز قائم. الرصيد غير كافٍ للمبلغ الملتقط {CurrencyHelper.FormatAmount(amountDue, ack.QuotedCurrency ?? client.AccountCurrency)}.",
                scheduled: true);
        }

        if (string.IsNullOrWhiteSpace(actorUserId))
        {
            await MarkFailedAsync(ack.Id, "لا يوجد مستخدم صالح لتسجيل قيد الدفع.", ct);
            return ClientPriceOfferJoinResult.Fail("تعذر إتمام الانضمام: مستخدم غير صالح.");
        }

        // منع إعادة الدخول المتوازي
        ack.JoinFinanceStatus = PriceOfferJoinFinanceStatus.Activating;
        ack.ActivationAttemptCount += 1;
        ack.LastActivationAttemptUtc = DateTime.UtcNow;
        ack.LastActivationError = null;
        ack.ConfirmedByUserId = TrimUser(actorUserId) ?? ack.ConfirmedByUserId;
        await Db.SaveChangesAsync(ct);

        ClientPortalSelfRenewOutcome renew = await selfRenew.ExecuteAsync(
            new ClientPortalSelfRenewCommand
            {
                ClientId = client.Id,
                ActorUserId = actorUserId,
                Notes = $"انضمام لعرض الأسعار #{offer.Id}: {offer.Title} (مبلغ ملتقط)",
                ExactReferenceNumber = paymentRef,
                FixedAmountDue = amountDue,
                OperationType = "OfferJoin"
            },
            ct);

        if (renew.Status != ClientPortalSelfRenewStatus.Success)
        {
            bool topUp = renew.Status == ClientPortalSelfRenewStatus.InsufficientBalance;
            bool maintenance = renew.RedirectToMaintenanceInvoices;
            string err = renew.Message ?? "تعذر إتمام الانضمام للعرض.";

            // أعد للحجز إن كان نقص رصيد؛ وإلا Failed قابل لإعادة المحاولة الآمنة عبر المرجع الثابت
            CompanyPriceOfferAcknowledgement tracked = await Db.CompanyPriceOfferAcknowledgements
                .FirstAsync(a => a.Id == ack.Id, ct);
            tracked.LastActivationError = err.Length > 500 ? err[..500] : err;
            tracked.LastActivationAttemptUtc = DateTime.UtcNow;
            tracked.JoinFinanceStatus = topUp
                ? PriceOfferJoinFinanceStatus.Scheduled
                : PriceOfferJoinFinanceStatus.Failed;
            await Db.SaveChangesAsync(ct);

            return ClientPriceOfferJoinResult.Fail(err, topUp: topUp, maintenance: maintenance);
        }

        // VIP فقط بعد نجاح القيد المالي
        await TryApplyVipAfterPaymentAsync(offer, client, ct);

        CompanyPriceOfferAcknowledgement charged = await Db.CompanyPriceOfferAcknowledgements
            .FirstAsync(a => a.Id == ack.Id, ct);
        await MarkChargedAsync(charged, renew.PaymentReference ?? paymentRef, ct);

        return ClientPriceOfferJoinResult.Success(
            renew.Message ?? "تم انضمامك للعرض وخصم المبلغ الملتقط من المحفظة بنجاح.");
    }

    /// <summary>
    /// مبلغ الانضمام من حقول العرض الترويجي أولاً، ثم سعر الباقة كاحتياط.
    /// </summary>
    private async Task<(decimal Amount, PricingCurrency Currency, decimal? BasePrice, decimal? VatAmount)>
        ResolveJoinAmountDueAsync(CompanyPriceOffer offer, Client client, CancellationToken ct)
    {
        if (await TryResolveOfferDefinedAmountAsync(offer, client, ct) is { } defined)
        {
            return defined;
        }

        (decimal basePrice, decimal vatAmount, decimal total) =
            await vipPolicy.ApplyMonthlyPriceAsync(client, ct);
        return (total, client.AccountCurrency, basePrice, vatAmount);
    }

    /// <summary>
    /// سعر صريح من حقول العرض فقط (بدون احتياط سعر الباقة) — لتصحيح الحجوزات دون كسر التجميد.
    /// </summary>
    private async Task<(decimal Amount, PricingCurrency Currency, decimal? BasePrice, decimal? VatAmount)?>
        TryResolveOfferDefinedAmountAsync(CompanyPriceOffer offer, Client client, CancellationToken ct)
    {
        CompanyPriceOfferPrimaryAction action = offer.ActionMode != 0
            ? offer.ActionMode
            : PriceOfferScenarioCatalog.Get(offer.Scenario)?.PrimaryAction
              ?? CompanyPriceOfferPrimaryAction.ProfilePrice;

        if (action == CompanyPriceOfferPrimaryAction.ProfilePrice)
        {
            if (offer.UnifiedPriceSyp is >= 0)
            {
                decimal unified = offer.UnifiedPriceSyp.Value;
                return (unified, client.AccountCurrency, unified, 0m);
            }

            if (offer.UsePercentPriceCut && offer.DiscountPercent is > 0)
            {
                BillableInternetPackage billable = await vipPolicy.ResolveBillablePackageAsync(client, ct);
                decimal profilePrice = billable.ProfileId > 0 ? billable.Price : client.Profile?.Price ?? 0m;
                decimal vatPct = billable.ProfileId > 0 ? billable.VatPercentage : client.Profile?.VATPercentage ?? 0m;
                if (profilePrice > 0)
                {
                    decimal percent = Math.Clamp(offer.DiscountPercent.Value, 0m, 100m);
                    decimal cutBase = Math.Round(profilePrice * (1m - percent / 100m), 2, MidpointRounding.AwayFromZero);
                    decimal cutVat = Math.Round(cutBase * (vatPct / 100m), 2, MidpointRounding.AwayFromZero);
                    decimal cutTotal = cutBase + cutVat;
                    if (cutTotal > 0)
                    {
                        return (cutTotal, client.AccountCurrency, cutBase, cutVat);
                    }
                }
            }
        }

        if (action == CompanyPriceOfferPrimaryAction.WalletTopUp && offer.FixedAmountSyp is > 0)
        {
            decimal fixedAmt = offer.FixedAmountSyp.Value;
            return (fixedAmt, client.AccountCurrency, fixedAmt, 0m);
        }

        if (offer.FixedAmountSyp is > 0
            && action is not CompanyPriceOfferPrimaryAction.VipDiscount)
        {
            decimal fixedAmt = offer.FixedAmountSyp.Value;
            return (fixedAmt, client.AccountCurrency, fixedAmt, 0m);
        }

        return null;
    }

    /// <summary>
    /// يصحّح اللقطة للحجوزات غير المدفوعة فقط عند وجود سعر عرض صريح يختلف عنها.
    /// لا يمسّ Charged ولا يعيد حساب سعر الباقة المتغيّر.
    /// </summary>
    private async Task TryCorrectOpenQuoteAsync(
        CompanyPriceOfferAcknowledgement ack,
        CompanyPriceOffer offer,
        Client client,
        CancellationToken ct)
    {
        if (ack.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Charged || ack.JoinedAtUtc != null)
        {
            return;
        }

        if (ack.JoinFinanceStatus is not (
            PriceOfferJoinFinanceStatus.Scheduled
            or PriceOfferJoinFinanceStatus.Failed
            or PriceOfferJoinFinanceStatus.None
            or PriceOfferJoinFinanceStatus.Activating))
        {
            return;
        }

        if (ack.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Activating
            && ack.QuotedAmountDue is > 0)
        {
            return;
        }

        if (await TryResolveOfferDefinedAmountAsync(offer, client, ct) is not { } defined)
        {
            return;
        }

        (decimal amount, PricingCurrency currency, decimal? _, decimal? __) = defined;
        if (amount <= 0)
        {
            return;
        }

        bool needsUpdate = ack.QuotedAmountDue is null or <= 0
            || ack.QuotedAmountDue.Value != amount
            || ack.QuotedCurrency != currency;

        if (!needsUpdate)
        {
            return;
        }

        ack.QuotedAmountDue = amount;
        ack.QuotedCurrency = currency;
        ack.QuotedAtUtc = DateTime.UtcNow;
        await Db.SaveChangesAsync(ct);
    }

    private async Task TryApplyVipAfterPaymentAsync(CompanyPriceOffer offer, Client client, CancellationToken ct)
    {
        CompanyPriceOfferPrimaryAction action = offer.ActionMode != 0
            ? offer.ActionMode
            : PriceOfferScenarioCatalog.Get(offer.Scenario)?.PrimaryAction
              ?? CompanyPriceOfferPrimaryAction.ProfilePrice;

        if (action != CompanyPriceOfferPrimaryAction.VipDiscount || client.IsVip)
        {
            return;
        }

        decimal percent = Math.Clamp(offer.DiscountPercent ?? 0m, 0m, 100m);
        if (percent <= 0 || !client.NetworkId.HasValue)
        {
            return;
        }

        try
        {
            await lifecycle.BulkSetVipAsync(
                client.NetworkId.Value,
                [client.Id],
                isVip: true,
                note: $"انضمام عرض #{offer.Id} بعد الدفع",
                benefitKind: ClientVipBenefitKind.Discount,
                discountPercent: percent,
                applyBenefits: true,
                ct: ct);
        }
        catch
        {
            // الدفع نجح؛ فشل VIP لا يعيد الخصم — يُعالَج تشغيلياً
        }
    }

    private async Task MarkChargedAsync(
        CompanyPriceOfferAcknowledgement ack,
        string paymentReference,
        CancellationToken ct)
    {
        ack.JoinedAtUtc = DateTime.UtcNow;
        ack.JoinPaymentReference = paymentReference.Length > 80 ? paymentReference[..80] : paymentReference;
        ack.JoinFinanceStatus = PriceOfferJoinFinanceStatus.Charged;
        ack.LastActivationError = null;
        await Db.SaveChangesAsync(ct);
    }

    private async Task MarkFailedAsync(int ackId, string error, CancellationToken ct)
    {
        CompanyPriceOfferAcknowledgement? ack = await Db.CompanyPriceOfferAcknowledgements
            .FirstOrDefaultAsync(a => a.Id == ackId, ct);
        if (ack == null || ack.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Charged)
        {
            return;
        }

        ack.JoinFinanceStatus = PriceOfferJoinFinanceStatus.Failed;
        ack.LastActivationError = error.Length > 500 ? error[..500] : error;
        ack.LastActivationAttemptUtc = DateTime.UtcNow;
        ack.ActivationAttemptCount += 1;
        await Db.SaveChangesAsync(ct);
    }

    private async Task MarkCancelledAsync(int ackId, string reason, CancellationToken ct)
    {
        CompanyPriceOfferAcknowledgement? ack = await Db.CompanyPriceOfferAcknowledgements
            .FirstOrDefaultAsync(a => a.Id == ackId, ct);
        if (ack == null || ack.JoinFinanceStatus == PriceOfferJoinFinanceStatus.Charged)
        {
            return;
        }

        ack.JoinFinanceStatus = PriceOfferJoinFinanceStatus.Cancelled;
        ack.LastActivationError = reason.Length > 500 ? reason[..500] : reason;
        ack.LastActivationAttemptUtc = DateTime.UtcNow;
        await Db.SaveChangesAsync(ct);
    }

    private async Task TryNotifyCancellationAsync(int clientId, CompanyPriceOffer offer, CancellationToken ct)
    {
        try
        {
            string? userId = await Db.Users.AsNoTracking()
                .Where(u => u.ClientId == clientId)
                .Select(u => u.Id)
                .FirstOrDefaultAsync(ct);
            if (string.IsNullOrWhiteSpace(userId))
            {
                return;
            }

            string key = $"PriceOfferCancel:{offer.Id}:{userId}";
            bool exists = await Db.UserNotifications.AsNoTracking().AnyAsync(n => n.Key == key, ct);
            if (exists)
            {
                return;
            }

            Db.UserNotifications.Add(new UserNotification
            {
                Key = key,
                UserId = userId,
                NetworkId = offer.ScopeNetworkId,
                Type = NotificationType.PriceOfferAvailable,
                Title = "أُلغي حجز عرض أسعار",
                Message = $"أُلغي حجز انضمامك لعرض «{offer.Title}» لأن العرض أُغلق أو انتهت مدته. لم يُخصم أي مبلغ.",
                CreatedAt = DateTime.Now,
                IsRead = false
            });
            await Db.SaveChangesAsync(ct);
        }
        catch
        {
            // إشعار أفضل مجهود
        }
    }

    private static string BuildOfferJoinReference(int offerId, int ackId)
    {
        string reference = $"OFFERJOIN-{offerId}-{ackId}";
        return reference.Length > 40 ? reference[..40] : reference;
    }

    private static (string Phase, string Hint) ResolvePhase(
        ClientPriceOfferCard card,
        PriceOfferJoinFinanceStatus finance,
        bool insufficient,
        CompanyPriceOfferAcknowledgement? ack)
    {
        if (finance == PriceOfferJoinFinanceStatus.Charged || card.HasJoined)
        {
            return ("منضم ومخصوم", "تم خصم المبلغ الملتقط وتفعيل الاشتراك. لن يُعاد الخصم.");
        }

        if (finance == PriceOfferJoinFinanceStatus.Cancelled)
        {
            return ("ملغى", ack?.LastActivationError ?? "أُلغي حجز الانضمام دون خصم.");
        }

        if (finance == PriceOfferJoinFinanceStatus.Failed)
        {
            return (
                "تعذر التفعيل",
                (ack?.LastActivationError ?? "فشل آخر محاولة تفعيل.")
                + " يمكنك إعادة المحاولة بأمان؛ النظام يمنع الخصم المزدوج عبر مرجع دفع ثابت.");
        }

        if (finance is PriceOfferJoinFinanceStatus.Scheduled or PriceOfferJoinFinanceStatus.Activating
            || card.HasScheduledJoin)
        {
            string when = card.ScheduledActivateOn?.ToString("yyyy-MM-dd")
                ?? card.StartsOn?.ToString("yyyy-MM-dd")
                ?? "بداية الحملة";
            string amount = ack?.QuotedAmountDue is > 0
                ? $" المبلغ الملتقط: {CurrencyHelper.FormatAmount(ack.QuotedAmountDue.Value, ack.QuotedCurrency ?? PricingCurrency.SYP_New)}."
                : string.Empty;
            return (
                "انضمام مجدول",
                $"تم حجز انضمامك.{amount} سيُفعَّل تلقائياً عند توفّر الرصيد وبدء الحملة (من {when}) مرة واحدة فقط.");
        }

        if (!card.HasStarted)
        {
            return (
                "مرحلة الإعلان",
                $"يمكنك الانضمام الآن حتى بدون رصيد كافٍ. يُلتقط المبلغ ويُجدول التفعيل عند {card.StartsOn:yyyy-MM-dd}.");
        }

        if (insufficient)
        {
            return (
                "رصيد غير كافٍ",
                "يمكنك الانضمام الآن: يُحجز المبلغ الملتقط ويُفعَّل تلقائياً بعد شحن المحفظة دون خصم مزدوج.");
        }

        return (
            "العرض ساري",
            "انضم الآن ليُلتقط المبلغ ويُخصم من محفظتك ويُمدَّد اشتراكك شهراً.");
    }

    private static string? TrimUser(string? userId) =>
        string.IsNullOrWhiteSpace(userId) ? null : (userId.Length > 200 ? userId[..200] : userId);
}
