using Microsoft.Extensions.Options;
using RadaTik.Domain.Clients;
using RadaTik.Domain.CollectionPoint;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services.Clients;
using RadaTik.Services.Payments;
using RadaTik.Services.Payments.ShamCash;
using RadaTik.ViewModels.ClientPortal;

namespace RadaTik.Services.ClientPortal;

public sealed class ClientPortalRenewalPageService(
    IClientVipPolicyService vipPolicy,
    IClientRenewalGuardService renewalGuardService,
    IClientPaymentIntentService smartPay,
    ISmartPaySettingsService smartPaySettings,
    IOptions<ShamCashEpayOptions> epayOptions) : IClientPortalRenewalPageService
{
    public async Task<RenewSubscriptionViewModel> BuildPageAsync(
        Client client,
        CancellationToken ct = default)
    {
        DateTime now = DateTime.Now;
        OverdueRenewalPolicy policy = OverdueRenewalPolicy.PayArrears;
        bool smartPayEnabled = false;
        bool apiPayEnabled = false;
        if (client.NetworkId.HasValue)
        {
            smartPayEnabled = await smartPay.IsEnabledForClientNetworkAsync(client.NetworkId.Value, ct);
            SmartPayCompanyOptions options =
                await smartPaySettings.GetOptionsForNetworkAsync(client.NetworkId.Value, ct);
            policy = options.OverdueRenewalPolicy;

            if (smartPayEnabled && epayOptions.Value.IsConfigured)
            {
                int? companyId =
                    await smartPaySettings.ResolveCompanyNetworkIdAsync(client.NetworkId.Value, ct);
                apiPayEnabled = companyId.HasValue
                    && ShamCashMerchantModel.IsCompanyAllowedOnMerchantAccount(
                        epayOptions.Value,
                        companyId.Value);
            }
        }

        int months = SubscriptionRenewalMath.ResolveBillableMonths(
            client.AccountExpirationDate,
            now,
            policy);

        BillableInternetPackage billable = await vipPolicy.ResolveBillablePackageAsync(client, ct);
        (decimal basePrice, decimal vatAmount, decimal pricedTotal) =
            await vipPolicy.ApplyMonthlyPriceAsync(client, ct);
        decimal amountDue = pricedTotal * months;
        decimal vatPercentage = billable.ProfileId > 0
            ? billable.VatPercentage
            : client.Profile?.VATPercentage ?? 0m;
        string subscriptionName = !string.IsNullOrWhiteSpace(billable.Name)
            ? billable.Name!
            : client.Profile?.Name ?? "اشتراك غير محدد";
        bool isExpired = client.AccountExpirationDate.HasValue && client.AccountExpirationDate.Value < now;
        bool isExpiringSoon = client.AccountExpirationDate.HasValue &&
                             client.AccountExpirationDate.Value >= now &&
                             client.AccountExpirationDate.Value <= now.AddDays(7);
        RenewalBlockResult renewalGuard =
            await renewalGuardService.CheckBlockingInvoicesAsync(client.Id, ct);
        bool canRenewFromWallet = RenewalEligibilityRules.CanRenewFromWallet(
            renewalGuard.CanRenew,
            client.Balance,
            amountDue);

        List<RenewSubscriptionItemViewModel> dueSubscriptions =
        [
            new RenewSubscriptionItemViewModel
            {
                SubscriptionName = subscriptionName,
                ExpirationDate = client.AccountExpirationDate,
                BasePrice = basePrice * months,
                VatPercentage = vatPercentage,
                VatAmount = vatAmount * months,
                AmountDue = amountDue,
                IsExpired = isExpired,
                IsExpiringSoon = isExpiringSoon,
                CanRenewFromWallet = canRenewFromWallet,
                SubscriptionStatus = isExpired ? "منتهي" : (isExpiringSoon ? "ينتهي قريباً" : "ساري"),
                PaymentStatus = amountDue <= 0
                    ? "غير متوفر"
                    : (!renewalGuard.CanRenew
                        ? "معلّق بسبب فواتير صيانة مستحقة"
                        : (canRenewFromWallet ? "جاهز للتجديد" : "بانتظار تغذية رصيد")),
                IsPrimaryInternetSubscription = true
            }
        ];

        return new RenewSubscriptionViewModel
        {
            ClientId = client.Id,
            WalletBalance = client.Balance,
            DueSubscriptions = dueSubscriptions,
            HasBlockingInvoices = !renewalGuard.CanRenew,
            BlockingInvoicesCount = renewalGuard.PendingInvoicesCount,
            BlockingInvoicesTotal = renewalGuard.TotalOutstanding,
            SmartPayEnabled = smartPayEnabled,
            ShamCashApiPayEnabled = apiPayEnabled,
            LastRenewalDate = client.LastRenewalDate,
            IsRenewedThisMonth = ClientRenewalMarkers.IsRenewedThisMonth(client.LastRenewalDate, now)
        };
    }
}
