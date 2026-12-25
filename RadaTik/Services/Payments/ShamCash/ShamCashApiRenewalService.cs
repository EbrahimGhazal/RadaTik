using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RadaTik.Data;
using RadaTik.Domain.CollectionPoint;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services.Clients;
using RadaTik.Services.Payments.Channels;

namespace RadaTik.Services.Payments.ShamCash;

public sealed class ShamCashApiRenewalService(
    ApplicationDbContext db,
    IShamCashEpayClient epay,
    IOptions<ShamCashEpayOptions> optionsAccessor,
    ISmartPaySettingsService smartPaySettings,
    ICollectionCommissionEstimateService commissionEstimate,
    IClientVipPolicyService vipPolicy) : IShamCashApiRenewalService
{
    private readonly ShamCashEpayOptions _options = optionsAccessor.Value;

    public async Task<ShamCashApiRenewalPreview?> PreviewBySubscriberCodeAsync(
        string subscriberCode,
        CancellationToken ct = default)
    {
        Client? client = await ResolveClientByCodeAsync(subscriberCode, ct);
        if (client?.NetworkId is not int networkId)
        {
            return null;
        }

        int? companyId = await smartPaySettings.ResolveCompanyNetworkIdAsync(networkId, ct);
        if (!companyId.HasValue)
        {
            return null;
        }

        ShamCashInvoiceLines invoice = await BuildInvoiceAsync(client, networkId, ct);
        return new ShamCashApiRenewalPreview
        {
            ClientId = client.Id,
            ClientName = client.Name ?? client.UserName ?? $"#{client.Id}",
            SubscriberCode = SmartPaySubscriberCode.Build(
                companyId.Value,
                client.PhoneNumber,
                client.Id),
            NetworkId = networkId,
            CompanyNetworkId = companyId.Value,
            Invoice = invoice,
            ProfileName = client.Profile?.Name,
            OverduePolicy = invoice.OverduePolicy,
            BillableMonths = invoice.BillableMonths,
            MonthNames = invoice.MonthNames
        };
    }

    public async Task<ShamCashApiRenewalStartResult> StartRenewalPaymentAsync(
        string subscriberCode,
        string absoluteCallbackUrl,
        string absoluteRedirectUrl,
        string? actorUserId,
        CancellationToken ct = default)
    {
        if (!_options.IsConfigured)
        {
            return ShamCashApiRenewalStartResult.Fail(
                "تكامل شام كاش API غير مفعّل أو غير مُعدّ (Staging).");
        }

        ShamCashApiRenewalPreview? preview =
            await PreviewBySubscriberCodeAsync(subscriberCode, ct);
        if (preview == null)
        {
            return ShamCashApiRenewalStartResult.Fail("كود المشترك غير صالح أو غير موجود.");
        }

        if (!ShamCashMerchantModel.IsCompanyAllowedOnMerchantAccount(_options, preview.CompanyNetworkId))
        {
            return ShamCashApiRenewalStartResult.Fail(
                "التحصيل عبر حساب تاجر رادتك لهذه الشركة غير مسموح حالياً. " +
                "اضبط ShamCashEpay:PilotSingleCompanyNetworkId أو سجّل موافقة شام كاش الخطية.");
        }

        if (preview.Invoice.Total <= 0m)
        {
            return ShamCashApiRenewalStartResult.Fail("لا يوجد مبلغ تجديد صالح.");
        }

        Client client = await db.Clients.FirstAsync(c => c.Id == preview.ClientId, ct);
        DateTime now = DateTime.Now;
        string billNo = $"RT{preview.ClientId}-{now:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}";
        if (billNo.Length > 120)
        {
            billNo = billNo[..120];
        }

        string? actor = await ShamCashSettlementActor.ResolveUserIdAsync(
            db, _options, actorUserId, ct);
        if (string.IsNullOrWhiteSpace(actor))
        {
            return ShamCashApiRenewalStartResult.Fail(
                "تعذر تحديد مستخدم نظام لتسجيل العملية. اضبط ShamCashEpay:SettlementActorUserId.");
        }

        bool skipCommission = ShamCashInvoiceLineBuilder.ShouldSkipCollectionCommissionCharge(
            preview.Invoice.PlatformFee);

        ClientPaymentIntent intent = new()
        {
            PublicCode = preview.SubscriberCode,
            ClientId = preview.ClientId,
            NetworkId = preview.NetworkId,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager,
            ExpectedAmount = preview.Invoice.Total,
            RenewalNet = preview.Invoice.RenewalNet,
            PlatformFee = preview.Invoice.PlatformFee,
            BillableMonths = preview.Invoice.BillableMonths,
            CyclePrice = preview.Invoice.CyclePrice,
            SkipCollectionCommission = skipCommission,
            ChannelKey = ShamCashApiPaymentChannel.ChannelKey,
            ProviderBillNo = billNo,
            Currency = client.AccountCurrency == PricingCurrency.USD
                ? PricingCurrency.USD
                : PricingCurrency.SYP_New,
            Purpose = ClientPaymentIntentPurpose.AutoAllocate,
            Status = ClientPaymentIntentStatus.PendingCheckout,
            Provider = ClientPaymentProvider.ShamCash,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(ShamCashEpayApiContract.BillLifetimeMinutes),
            CreatedByUserId = actor
        };

        db.ClientPaymentIntents.Add(intent);
        db.ShamCashApiSettlementRecords.Add(new ShamCashApiSettlementRecord
        {
            ClientPaymentIntent = intent,
            CompanyNetworkId = preview.CompanyNetworkId,
            ProviderBillNo = billNo,
            RenewalNet = preview.Invoice.RenewalNet,
            PlatformFee = preview.Invoice.PlatformFee,
            TotalPaid = preview.Invoice.Total,
            Currency = intent.Currency,
            Status = ShamCashApiSettlementStatus.Pending,
            CreatedAt = now,
            Notes = ShamCashMerchantModel.SettlementModeInternalLedger
        });

        await db.SaveChangesAsync(ct);

        int currencyId = intent.Currency == PricingCurrency.USD
            ? ShamCashEpayApiContract.CurrencyId.Usd
            : ShamCashEpayApiContract.CurrencyId.Syp;

        string amount = preview.Invoice.Total.ToString(
            "0.##",
            System.Globalization.CultureInfo.InvariantCulture);

        string note =
            $"تجديد {preview.ClientName} | {preview.Invoice.BillableMonths} شهر | صافي {preview.Invoice.RenewalNet:0.##} + عمولة رادتك {preview.Invoice.PlatformFee:0.##}";

        // إرفاق billNo لصفحة العودة حتى تظهر نتيجة واضحة (نجاح/فشل)
        string redirectWithBill = AppendQuery(absoluteRedirectUrl, "billNo", billNo);

        try
        {
            ShamCashBill bill = await epay.CreateBillAsync(
                new ShamCashCreateBillRequest
                {
                    BillNo = billNo,
                    Amount = amount,
                    CurrencyId = currencyId,
                    CallbackUrl = absoluteCallbackUrl,
                    RedirectUrl = redirectWithBill,
                    Note = note.Length <= 500 ? note : note[..500]
                },
                ct);

            intent.PaymentUrl = bill.PaymentUrl;
            db.ShamCashApiAuditLogs.Add(new ShamCashApiAuditLog
            {
                Direction = "Response",
                Endpoint = ShamCashEpayApiContract.Endpoints.CreateBill,
                BillNo = billNo,
                ClientPaymentIntentId = intent.Id,
                HttpStatus = 200,
                ResultCode = ShamCashEpayApiContract.ResultCode.Success,
                PayloadSummary =
                    $"amount={amount}; paymentUrl={(string.IsNullOrEmpty(bill.PaymentUrl) ? "missing" : "set")}",
                CreatedAt = DateTime.Now
            });
            await db.SaveChangesAsync(ct);

            if (string.IsNullOrWhiteSpace(bill.PaymentUrl))
            {
                return ShamCashApiRenewalStartResult.Fail("شام كاش لم تُرجع رابط دفع.");
            }

            return ShamCashApiRenewalStartResult.Ok(
                intent.Id,
                bill.PaymentUrl!,
                billNo,
                preview.Invoice);
        }
        catch (ShamCashEpayException ex)
        {
            intent.Status = ClientPaymentIntentStatus.Cancelled;
            intent.AdminNotes = Truncate($"فشل createBill: {ex.Message}", 500);
            db.ShamCashApiAuditLogs.Add(new ShamCashApiAuditLog
            {
                Direction = "Error",
                Endpoint = ShamCashEpayApiContract.Endpoints.CreateBill,
                BillNo = billNo,
                ClientPaymentIntentId = intent.Id,
                ResultCode = ex.Code,
                HttpStatus = ex.HttpStatus,
                PayloadSummary = Truncate(ex.Message, 2000),
                CreatedAt = DateTime.Now
            });
            await db.SaveChangesAsync(ct);
            return ShamCashApiRenewalStartResult.Fail($"فشل إنشاء فاتورة شام كاش: {ex.Message}");
        }
    }

    public Task<ClientPaymentIntent?> GetIntentByBillNoAsync(string billNo, CancellationToken ct = default) =>
        db.ClientPaymentIntents.AsNoTracking()
            .FirstOrDefaultAsync(i => i.ProviderBillNo == billNo, ct);

    private async Task<ShamCashInvoiceLines> BuildInvoiceAsync(
        Client client,
        int networkId,
        CancellationToken ct)
    {
        SmartPayCompanyOptions options =
            await smartPaySettings.GetOptionsForNetworkAsync(networkId, ct);
        OverdueRenewalPolicy policy = options.OverdueRenewalPolicy;
        DateTime now = DateTime.Now;
        int months = SubscriptionRenewalMath.ResolveBillableMonths(
            client.AccountExpirationDate,
            now,
            policy);
        IReadOnlyList<string> monthNames = SubscriptionRenewalMath.ResolveBillableMonthNames(
            client.AccountExpirationDate,
            now,
            policy);

        (_, _, decimal cycleTotal) = await vipPolicy.ApplyMonthlyPriceAsync(client, ct);
        decimal renewalNet = Math.Round(cycleTotal * months, 2, MidpointRounding.AwayFromZero);
        CollectionCommissionEstimate estimate =
            await commissionEstimate.EstimateAsync(renewalNet, ct);
        decimal percent = estimate.HasPricing ? estimate.Percent : 0m;
        return ShamCashInvoiceLineBuilder.Build(
            cycleTotal,
            months,
            percent,
            policy,
            monthNames);
    }

    private async Task<Client?> ResolveClientByCodeAsync(string subscriberCode, CancellationToken ct)
    {
        string code = (subscriberCode ?? string.Empty).Trim();
        if (code.Length < 4 || !code.All(char.IsDigit))
        {
            return null;
        }

        // مسار سريع: نية سابقة بنفس الكود
        int? priorClientId = await db.ClientPaymentIntents.AsNoTracking()
            .Where(i => i.PublicCode == code)
            .OrderByDescending(i => i.Id)
            .Select(i => (int?)i.ClientId)
            .FirstOrDefaultAsync(ct);
        if (priorClientId is int priorId)
        {
            Client? fromIntent = await LoadClientAsync(priorId, ct);
            if (fromIntent != null && await CodeMatchesAsync(fromIntent, code, ct))
            {
                return fromIntent;
            }
        }

        // مسار سريع: لاحقة الكود = ClientId (بدون تحميل كل مشتركي الشركة)
        int maxSuffix = Math.Min(8, code.Length - 1);
        for (int len = maxSuffix; len >= 1; len--)
        {
            if (!int.TryParse(code.AsSpan(code.Length - len), out int clientId) || clientId <= 0)
            {
                continue;
            }

            Client? candidate = await LoadClientAsync(clientId, ct);
            if (candidate == null)
            {
                continue;
            }

            if (await CodeMatchesAsync(candidate, code, ct))
            {
                return candidate;
            }
        }

        return null;
    }

    private Task<Client?> LoadClientAsync(int clientId, CancellationToken ct) =>
        db.Clients.AsNoTracking()
            .Include(c => c.Profile)
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);

    private async Task<bool> CodeMatchesAsync(Client client, string code, CancellationToken ct)
    {
        if (client.NetworkId is not int networkId)
        {
            return false;
        }

        int? companyId = await smartPaySettings.ResolveCompanyNetworkIdAsync(networkId, ct);
        if (!companyId.HasValue)
        {
            return false;
        }

        if (_options.PilotSingleCompanyNetworkId is int pilot &&
            pilot > 0 &&
            companyId.Value != pilot &&
            !_options.WrittenMultiCompanyApprovalOnFile)
        {
            return false;
        }

        string built = SmartPaySubscriberCode.Build(companyId.Value, client.PhoneNumber, client.Id);
        return string.Equals(built, code, StringComparison.Ordinal);
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];

    private static string AppendQuery(string absoluteUrl, string key, string value)
    {
        if (string.IsNullOrWhiteSpace(absoluteUrl))
        {
            return absoluteUrl;
        }

        string sep = absoluteUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{absoluteUrl}{sep}{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}";
    }
}
