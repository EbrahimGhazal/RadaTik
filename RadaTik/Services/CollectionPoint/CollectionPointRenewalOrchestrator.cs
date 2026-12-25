using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Data;
using RadaTik.Domain.CollectionPoint;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using RadaTik.Services.Payments;
using RadaTik.Services.PriceOffers;

namespace RadaTik.Services.CollectionPoint;

public sealed class CollectionPointRenewalOrchestrator(
    ApplicationDbContext context,
    ICollectionPaymentService collectionPaymentService,
    ICollectionCommissionChargeService collectionCommissionChargeService,
    IClientRenewalGuardService clientRenewalGuardService,
    ICurrencyHelper currencyHelper,
    ICompanyFinancialHelper companyFinancial,
    IClientVipPolicyService vipPolicy,
    IMikroTikPppoeUserService mikroTikPppoe,
    IClientPriceOfferJoinService priceOfferJoin,
    ISmartPaySettingsService smartPaySettings)
    : ApplicationServiceBase(context), ICollectionPointRenewalOrchestrator
{
    private readonly ICollectionPaymentService _collectionPayment = collectionPaymentService;
    private readonly ICollectionCommissionChargeService _commission = collectionCommissionChargeService;
    private readonly IClientRenewalGuardService _renewalGuard = clientRenewalGuardService;
    private readonly ICurrencyHelper _currency = currencyHelper;
    private readonly ICompanyFinancialHelper _companyFinancial = companyFinancial;
    private readonly IMikroTikPppoeUserService _mikroTikPppoe = mikroTikPppoe;
    private readonly IClientPriceOfferJoinService _priceOfferJoin = priceOfferJoin;

    public Task<CollectionPointOperationOutcome> PayBillAsync(PayBillCommand command, CancellationToken ct = default) =>
        ExecuteRenewalAsync(
            command.ClientId,
            command.UserId,
            networkId: null,
            notes: null,
            useClientNetworkForFinancial: true,
            redirectAction: "Index",
            redirectRouteValues: null,
            successPrefix: "تم تسديد",
            ct);

    public Task<CollectionPointOperationOutcome> PayAndRenewAsync(PayAndRenewCommand command, CancellationToken ct = default) =>
        ExecuteRenewalAsync(
            command.ClientId,
            command.UserId,
            command.NetworkId,
            command.Notes,
            useClientNetworkForFinancial: false,
            redirectAction: "ClientDetails",
            redirectRouteValues: new { id = command.ClientId },
            successPrefix: "تم التجديد المباشر بنجاح",
            ct,
            months => command.Notes ?? (months > 1 ? $"تجديد مباشر عن {months} أشهر متأخرة" : "تجديد مباشر"));

    private async Task<CollectionPointOperationOutcome> ExecuteRenewalAsync(
        int clientId,
        string userId,
        int? networkId,
        string? notes,
        bool useClientNetworkForFinancial,
        string redirectAction,
        object? redirectRouteValues,
        string successPrefix,
        CancellationToken ct,
        Func<int, string>? notesFactory = null)
    {
        Client? client = await Db.Clients
            .Include(c => c.Profile)
            .Include(c => c.Network)
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);

        if (client == null)
        {
            return CollectionPointOperationOutcome.Fail("لم يتم العثور على المشترك.", redirectAction, redirectRouteValues);
        }

        if (networkId.HasValue && client.NetworkId != networkId.Value)
        {
            return CollectionPointOperationOutcome.NotFoundClient();
        }

        CollectionPointAccount? account = await Db.CollectionPointAccounts
            .FirstOrDefaultAsync(a => a.UserId == userId, ct);
        if (account == null)
        {
            return CollectionPointOperationOutcome.Fail(
                "تعذر العثور على حساب نقطة التحصيل. يرجى التواصل مع مدير النظام.",
                redirectAction,
                redirectRouteValues);
        }

        RenewalPricing? pricing = await TryBuildRenewalPricingAsync(client, useClientNetworkForFinancial, ct);
        if (pricing == null)
        {
            return CollectionPointOperationOutcome.Fail(
                "لا يوجد سعر محدد للباقة.",
                redirectAction,
                redirectRouteValues);
        }

        RenewalBlockResult renewalGuard = await _renewalGuard.CheckBlockingInvoicesAsync(client.Id, ct);
        if (!renewalGuard.CanRenew)
        {
            return CollectionPointOperationOutcome.Fail(
                $"لا يمكن تنفيذ التجديد حالياً قبل تسديد جميع فواتير الصيانة المستحقة على المشترك (عدد الفواتير: {renewalGuard.PendingInvoicesCount}، إجمالي المستحقات: {renewalGuard.TotalOutstanding:N0} ل.س).",
                redirectAction,
                redirectRouteValues);
        }

        if (!pricing.Quote.Success)
        {
            return CollectionPointOperationOutcome.Fail(
                pricing.Quote.ErrorMessage ?? "تعذر احتساب التجديد.",
                redirectAction,
                redirectRouteValues);
        }

        if (account.Balance < pricing.Quote.PointChargeSyp)
        {
            decimal totalBase = pricing.BasePricePerMonth * pricing.PendingMonths;
            decimal totalVat = pricing.VatPerMonth * pricing.PendingMonths;
            string dueLabel = _currency.FormatAmount(pricing.Quote.AmountDueAccount, client.AccountCurrency);
            return CollectionPointOperationOutcome.Fail(
                $"رصيد نقطة التحصيل غير كافٍ. المستحق {dueLabel} (خصم من النقطة: {SyrianCurrencyHelper.FormatNew(pricing.Quote.PointChargeSyp)} ل.س.ج — الأساسي: {totalBase:N0} + ضريبة {pricing.VatPercentage:N2}%: {totalVat:N0}) والرصيد: {SyrianCurrencyHelper.FormatNew(account.Balance)} ل.س.ج",
                redirectAction,
                redirectRouteValues);
        }

        await using IDbContextTransaction tx = await Db.Database.BeginTransactionAsync(ct);
        string referenceNumber;
        DateTime? newExpiration;
        int billedMonths;
        CollectionRenewalQuote committedQuote;
        decimal basePricePerMonth;
        decimal vatPerMonth;
        decimal vatPercentage;
        try
        {
            // قفل صفّي المشترك وحساب النقطة لمنع النقر المزدوج/السباق.
            if (Db.Database.IsRelational())
            {
                await Db.Database.ExecuteSqlRawAsync(
                    "SELECT 1 FROM [Clients] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0}",
                    clientId);
                await Db.Database.ExecuteSqlRawAsync(
                    "SELECT 1 FROM [CollectionPointAccounts] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0}",
                    account.Id);
                await Db.Entry(client).ReloadAsync(ct);
                await Db.Entry(client).Reference(c => c.Profile).LoadAsync(ct);
                await Db.Entry(client).Reference(c => c.Network).LoadAsync(ct);
                await Db.Entry(account).ReloadAsync(ct);
            }

            DateTime now = DateTime.Now;

            // منع تكرار التجديد خلال نافذة قصيرة (نقر مزدوج / إعادة إرسال النموذج).
            if (client.LastRenewalDate.HasValue
                && client.AccountExpirationDate.HasValue
                && client.AccountExpirationDate.Value > now
                && now - client.LastRenewalDate.Value < TimeSpan.FromMinutes(2))
            {
                await tx.RollbackAsync(ct);
                return CollectionPointOperationOutcome.Fail(
                    $"تم تجديد هذا الاشتراك قبل لحظات (حتى {client.AccountExpirationDate:yyyy/MM/dd HH:mm}). لم يُخصم مبلغ إضافي.",
                    redirectAction,
                    redirectRouteValues);
            }

            RenewalPricing? lockedPricing = await TryBuildRenewalPricingAsync(
                client,
                useClientNetworkForFinancial,
                ct);
            if (lockedPricing == null || !lockedPricing.Quote.Success)
            {
                await tx.RollbackAsync(ct);
                return CollectionPointOperationOutcome.Fail(
                    lockedPricing?.Quote.ErrorMessage ?? "تعذر احتساب التجديد.",
                    redirectAction,
                    redirectRouteValues);
            }

            pricing = lockedPricing;
            if (account.Balance < pricing.Quote.PointChargeSyp)
            {
                await tx.RollbackAsync(ct);
                return CollectionPointOperationOutcome.Fail(
                    $"رصيد نقطة التحصيل غير كافٍ. الرصيد: {SyrianCurrencyHelper.FormatNew(account.Balance)} ل.س.ج",
                    redirectAction,
                    redirectRouteValues);
            }

            decimal prevPointBalance = account.Balance;
            account.Balance -= pricing.Quote.PointChargeSyp;
            account.UpdatedAt = now;

            referenceNumber = BuildReferenceNumber("REN");
            string paymentNotes = notesFactory?.Invoke(pricing.PendingMonths)
                ?? notes
                ?? (pricing.PendingMonths > 1
                    ? $"تسديد متأخر {pricing.PendingMonths} أشهر وتجديد مباشر"
                    : "تسديد فاتورة وتجديد مباشر");

            PaymentTransaction payment = new()
            {
                ClientId = client.Id,
                NetworkId = client.NetworkId,
                PaymentDate = now,
                ReceivedByUserId = userId,
                OperationType = "Renewal",
                ReferenceNumber = referenceNumber,
                Notes = paymentNotes,
                PreviousClientBalance = client.Balance,
                NewClientBalance = client.Balance,
                PreviousPointBalance = prevPointBalance,
                NewPointBalance = account.Balance
            };
            _collectionPayment.FillRenewalPaymentTransaction(payment, pricing.Quote);
            Db.PaymentTransactions.Add(payment);

            client.AccountExpirationDate = SubscriptionRenewalMath.ResolveNewExpiration(
                client.AccountExpirationDate,
                now,
                pricing.PendingMonths,
                pricing.Policy,
                pricing.UnifiedEnd);
            client.LastRenewalDate = now;
            client.LastUpdated = now;
            client.IsActive = true;
            client.ConnectionStatus = "مفعل";

            await Db.SaveChangesAsync(ct);

            CollectionCommissionChargeResult commission = await _commission.ChargeAfterPaymentRecordedAsync(
                payment.Id,
                payment.CollectionAmountSyp,
                ct);
            if (!commission.Success)
            {
                await tx.RollbackAsync(ct);
                return CollectionPointOperationOutcome.Fail(
                    commission.ErrorMessage ?? "تعذر إتمام عمولة التحصيل (محفظة الشركة).",
                    redirectAction,
                    redirectRouteValues);
            }

            await tx.CommitAsync(ct);

            newExpiration = client.AccountExpirationDate;
            billedMonths = pricing.PendingMonths;
            committedQuote = pricing.Quote;
            basePricePerMonth = pricing.BasePricePerMonth;
            vatPerMonth = pricing.VatPerMonth;
            vatPercentage = pricing.VatPercentage;
        }
        catch (Exception)
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        // مايكروتيك بعد الـ commit: لا نلغي الدفع/التاريخ إذا فشل التفعيل على الراوتر.
        string mikroTikNote = string.Empty;
        if (!string.IsNullOrWhiteSpace(client.UserName) && newExpiration.HasValue)
        {
            try
            {
                await ClientServerPresenceHelper.RenewExpirationOnAllServersAsync(
                    Db,
                    _mikroTikPppoe,
                    client,
                    newExpiration.Value,
                    ct);
            }
            catch (Exception)
            {
                mikroTikNote =
                    " تم تسجيل التسديد وتاريخ الاشتراك، لكن تعذّر تفعيل مايكروتيك حالياً — أعد المزامنة من إدارة المشتركين.";
            }
        }

        decimal successBase = basePricePerMonth * billedMonths;
        decimal successVat = vatPerMonth * billedMonths;
        string paidLabel = _currency.RequiresExchangeAtCollection(client.AccountCurrency)
            ? $"{_currency.FormatAmount(committedQuote.AmountDueAccount, client.AccountCurrency)} (خصم {SyrianCurrencyHelper.FormatNew(committedQuote.PointChargeSyp)} ل.س.ج من النقطة)"
            : $"{SyrianCurrencyHelper.FormatNew(committedQuote.PointChargeSyp)} ل.س.ج";

        string successMessage = successPrefix.Contains("المباشر", StringComparison.Ordinal)
            ? $"{successPrefix} ({billedMonths} شهر/أشهر) بمبلغ {paidLabel} (الأساسي: {successBase:N0} + الضريبة {vatPercentage:N2}%: {successVat:N0}). المرجع: {referenceNumber}"
            : $"{successPrefix} {billedMonths} شهر/أشهر بمبلغ {paidLabel} (الأساسي: {successBase:N0} + الضريبة {vatPercentage:N2}%: {successVat:N0}) وتجديد اشتراك {client.UserName} مباشرة حتى {newExpiration:yyyy/MM/dd}. المرجع: {referenceNumber}";
        successMessage += mikroTikNote;

        try
        {
            ClientPriceOfferCollectionPointFulfillResult offerFulfill =
                await _priceOfferJoin.FulfillViaCollectionPointRenewalAsync(
                    client.Id,
                    referenceNumber,
                    ct);
            if (!string.IsNullOrWhiteSpace(offerFulfill.NoticeMessageAr))
            {
                successMessage = $"{successMessage} — {offerFulfill.NoticeMessageAr}";
            }
        }
        catch
        {
            // التجديد نجح؛ إكمال العرض أفضل مجهود ولا يُفشل العملية
        }

        return CollectionPointOperationOutcome.Success(successMessage, redirectAction, redirectRouteValues);
    }

    private async Task<RenewalPricing?> TryBuildRenewalPricingAsync(
        Client client,
        bool useClientNetworkForFinancial,
        CancellationToken ct)
    {
        (decimal basePricePerMonth, decimal vatPerMonth, decimal amountPerMonth) =
            await vipPolicy.ApplyMonthlyPriceAsync(client, ct);
        decimal vatPercentage = client.Profile?.VATPercentage ?? 0m;
        if (amountPerMonth <= 0m)
        {
            return null;
        }

        OverdueRenewalPolicy policy = OverdueRenewalPolicy.PayArrears;
        UnifiedSubscriptionEnd? unifiedEnd = null;
        if (client.NetworkId.HasValue)
        {
            SmartPayCompanyOptions options =
                await smartPaySettings.GetOptionsForNetworkAsync(client.NetworkId.Value, ct);
            policy = options.OverdueRenewalPolicy;
            unifiedEnd = options.EffectiveUnifiedEnd;
        }

        int pendingMonths = SubscriptionRenewalMath.ResolveBillableMonths(
            client.AccountExpirationDate,
            DateTime.Now,
            policy);
        decimal amountDueAccount = amountPerMonth * pendingMonths;

        int financialNetworkId = useClientNetworkForFinancial
            ? client.NetworkId ?? client.Id
            : client.NetworkId ?? throw new InvalidOperationException("شبكة المشترك غير محددة.");

        CompanyFinancialSnapshot financial = await _companyFinancial.GetSnapshotAsync(financialNetworkId, ct);
        CollectionRenewalQuote quote = _collectionPayment.QuoteAccountCharge(
            client.AccountCurrency,
            amountDueAccount,
            financial.DefaultUsdToSypExchangeRate);

        return new RenewalPricing(
            pendingMonths,
            policy,
            unifiedEnd,
            basePricePerMonth,
            vatPercentage,
            vatPerMonth,
            amountPerMonth,
            quote);
    }

    private static string BuildReferenceNumber(string operationType) =>
        $"{operationType}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..40];

    private sealed record RenewalPricing(
        int PendingMonths,
        OverdueRenewalPolicy Policy,
        UnifiedSubscriptionEnd? UnifiedEnd,
        decimal BasePricePerMonth,
        decimal VatPercentage,
        decimal VatPerMonth,
        decimal AmountPerMonth,
        CollectionRenewalQuote Quote);
}
