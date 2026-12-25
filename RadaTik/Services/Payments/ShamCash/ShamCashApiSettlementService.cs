using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Payments.Settlement;

namespace RadaTik.Services.Payments.ShamCash;

/// <summary>
/// تسوية ذرية بعد نجاح شام كاش API:
/// CompanyWallet += RenewalNet، PlatformRevenue += PlatformFee، تجديد بدون ازدواج عمولة.
/// </summary>
public sealed class ShamCashApiSettlementService(
    ApplicationDbContext db,
    IEnumerable<IPaymentSettlementOutcomeHandler> outcomeHandlers,
    IRequestNotificationService notifications,
    ISmartPaySettingsService smartPaySettings,
    IOptions<ShamCashEpayOptions> optionsAccessor) : IShamCashApiSettlementService
{
    private readonly ShamCashEpayOptions _options = optionsAccessor.Value;

    public async Task<SmartPaySettlementResult> SettlePaidAsync(
        string billNo,
        long? tranId,
        string? rawEventJson,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(billNo))
        {
            return SmartPaySettlementResult.Fail("رقم الفاتورة فارغ.");
        }

        string normalizedBill = billNo.Trim();
        string? txn = tranId?.ToString();

        ClientPaymentIntent? intent = await db.ClientPaymentIntents
            .Include(i => i.Client)
            .FirstOrDefaultAsync(i => i.ProviderBillNo == normalizedBill, ct);

        if (intent == null)
        {
            return SmartPaySettlementResult.Fail("لا توجد نية دفع مرتبطة بهذه الفاتورة.");
        }

        if (intent.Status == ClientPaymentIntentStatus.Settled)
        {
            return SmartPaySettlementResult.Ok(
                intent.CyclesApplied,
                intent.AllocatedToSubscription,
                intent.AllocatedToWallet,
                intent.NewExpirationDate);
        }

        if (intent.ChannelKey != Channels.ShamCashApiPaymentChannel.ChannelKey)
        {
            return SmartPaySettlementResult.Fail("الطلب ليس على قناة شام كاش API.");
        }

        if (string.IsNullOrWhiteSpace(txn))
        {
            return SmartPaySettlementResult.Fail("لا يوجد رقم عملية من شام كاش.");
        }

        bool txnDup = await db.ClientPaymentIntents.AnyAsync(
            i => i.ProviderTxnId == txn &&
                 i.Id != intent.Id &&
                 i.Status == ClientPaymentIntentStatus.Settled,
            ct);
        if (txnDup)
        {
            return SmartPaySettlementResult.Fail("رقم العملية مُعتمد مسبقاً على طلب آخر.");
        }

        ShamCashApiSettlementRecord? existingRecord = await db.ShamCashApiSettlementRecords
            .FirstOrDefaultAsync(r => r.ClientPaymentIntentId == intent.Id, ct);
        if (existingRecord?.Status == ShamCashApiSettlementStatus.Settled)
        {
            return SmartPaySettlementResult.Ok(
                intent.CyclesApplied,
                intent.AllocatedToSubscription,
                intent.AllocatedToWallet,
                intent.NewExpirationDate);
        }

        decimal renewalNet = intent.RenewalNet ?? 0m;
        decimal platformFee = intent.PlatformFee ?? 0m;
        decimal total = intent.ExpectedAmount;
        if (renewalNet <= 0m || Math.Abs(renewalNet + platformFee - total) > 0.01m)
        {
            return SmartPaySettlementResult.Fail("بنود الفاتورة غير متسقة (Net+Fee).");
        }

        int? companyNetworkId = await smartPaySettings.ResolveCompanyNetworkIdAsync(intent.NetworkId, ct);
        if (!companyNetworkId.HasValue)
        {
            return SmartPaySettlementResult.Fail("تعذر تحديد شبكة الشركة.");
        }

        Network? company = await db.Networks
            .FirstOrDefaultAsync(n => n.Id == companyNetworkId.Value && n.ParentNetworkId == null, ct);
        if (company == null)
        {
            return SmartPaySettlementResult.Fail("حساب الشركة غير موجود.");
        }

        if (intent.Client == null)
        {
            return SmartPaySettlementResult.Fail("تعذر العثور على المشترك.");
        }

        string? actorUserId = await ShamCashSettlementActor.ResolveUserIdAsync(
            db, _options, intent.CreatedByUserId, ct);
        if (string.IsNullOrWhiteSpace(actorUserId))
        {
            return SmartPaySettlementResult.Fail(
                "تعذر تحديد مستخدم نظام للتسوية. اضبط ShamCashEpay:SettlementActorUserId.");
        }

        PricingCurrency currency = intent.Currency == PricingCurrency.USD
            ? PricingCurrency.USD
            : PricingCurrency.SYP_New;

        await using IDbContextTransaction tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            if (db.Database.IsRelational())
            {
                await db.Database.ExecuteSqlRawAsync(
                    "SELECT 1 FROM [Clients] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0}",
                    intent.ClientId);
                await db.Database.ExecuteSqlRawAsync(
                    "SELECT 1 FROM [Networks] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0}",
                    company.Id);
                await db.Entry(intent.Client).ReloadAsync(ct);
                await db.Entry(company).ReloadAsync(ct);
                await db.Entry(intent).ReloadAsync(ct);
            }

            if (intent.Status == ClientPaymentIntentStatus.Settled)
            {
                await tx.RollbackAsync(ct);
                return SmartPaySettlementResult.Ok(
                    intent.CyclesApplied,
                    intent.AllocatedToSubscription,
                    intent.AllocatedToWallet,
                    intent.NewExpirationDate);
            }

            DateTime now = DateTime.Now;
            Client client = intent.Client;

            // رصيد المشترك = صافي التجديد فقط (العمولة للمنصة وليست للمحفظة)
            decimal prevClient = client.Balance;
            client.Balance += renewalNet;
            client.LastUpdated = now;

            db.ClientTopUpTransactions.Add(new ClientTopUpTransaction
            {
                ClientId = client.Id,
                Amount = renewalNet,
                PreviousBalance = prevClient,
                NewBalance = client.Balance,
                SourceType = ClientTopUpSource.SmartPay,
                CreatedByUserId = actorUserId,
                CreatedAt = now,
                Notes =
                    $"شام كاش API {intent.PublicCode} — فاتورة {normalizedBill} — صافي {renewalNet:N0}",
                NetworkId = intent.NetworkId
            });

            // محفظة الشركة: صافي فقط — بدون خصم عمولة تحصيل
            decimal companyBefore = CompanyWalletHelper.GetBalance(company, currency);
            CompanyWalletHelper.ApplyDelta(company, currency, renewalNet);
            decimal companyAfter = CompanyWalletHelper.GetBalance(company, currency);

            NetworkWalletTransaction companyTxn = new()
            {
                NetworkId = company.Id,
                Type = NetworkWalletTransactionType.SubscriptionCollectedRevenue,
                Currency = currency,
                SignedAmount = renewalNet,
                PreviousBalance = companyBefore,
                NewBalance = companyAfter,
                CreatedByUserId = actorUserId,
                CreatedAt = now,
                Notes =
                    $"إيراد تجديد شام كاش API صافي {renewalNet:N0} — نية #{intent.Id} — عملية {txn} (بدون خصم عمولة؛ محصّلة من المشترك)"
            };
            db.NetworkWalletTransactions.Add(companyTxn);

            // إيراد النظام: عمولة المنصة
            PlatformRevenueLedgerEntry? platformEntry = null;
            if (platformFee > 0m)
            {
                decimal prevPlatform = await db.PlatformRevenueLedgerEntries
                    .OrderByDescending(e => e.Id)
                    .Select(e => (decimal?)e.NewBalance)
                    .FirstOrDefaultAsync(ct) ?? 0m;

                platformEntry = new PlatformRevenueLedgerEntry
                {
                    Amount = platformFee,
                    Currency = currency,
                    PreviousBalance = prevPlatform,
                    NewBalance = prevPlatform + platformFee,
                    ClientPaymentIntentId = intent.Id,
                    ProviderTxnId = txn,
                    Source = "ShamCashApiGrossUp",
                    CreatedByUserId = actorUserId,
                    CreatedAt = now,
                    Notes =
                        $"عمولة منصة رادتك من فاتورة {normalizedBill} — نية #{intent.Id}"
                };
                db.PlatformRevenueLedgerEntries.Add(platformEntry);
            }

            intent.ProviderTxnId = txn;
            intent.ConfirmedAmount = total;
            intent.Status = ClientPaymentIntentStatus.Settled;
            intent.SettledAt = now;
            intent.ProcessedByUserId = actorUserId;
            intent.SkipCollectionCommission = true;
            intent.AdminNotes = SmartPayAmountRules.MergeAdminNotes(
                intent.AdminNotes,
                $"تسوية API تلقائية — Net {renewalNet:N0} + Fee {platformFee:N0}");

            await db.SaveChangesAsync(ct);

            ShamCashApiSettlementRecord record = existingRecord ?? new ShamCashApiSettlementRecord
            {
                ClientPaymentIntentId = intent.Id,
                CompanyNetworkId = company.Id,
                ProviderBillNo = normalizedBill,
                CreatedAt = now
            };
            if (existingRecord == null)
            {
                db.ShamCashApiSettlementRecords.Add(record);
            }

            record.ProviderTxnId = txn;
            record.RenewalNet = renewalNet;
            record.PlatformFee = platformFee;
            record.TotalPaid = total;
            record.Currency = currency;
            record.CompanyWalletTransactionId = companyTxn.Id;
            record.PlatformRevenueLedgerEntryId = platformEntry?.Id;
            record.Status = ShamCashApiSettlementStatus.Settled;
            record.SettledAt = now;
            record.RawEventJson = Truncate(rawEventJson, 8000);
            record.Notes = "Settled idempotent by ProviderTxnId";

            db.ShamCashApiAuditLogs.Add(new ShamCashApiAuditLog
            {
                Direction = "WebhookOrQuery",
                Endpoint = "settlePaid",
                BillNo = normalizedBill,
                ClientPaymentIntentId = intent.Id,
                HttpStatus = 200,
                ResultCode = ShamCashEpayApiContract.ResultCode.Success,
                PayloadSummary = Truncate(
                    $"tranId={txn}; net={renewalNet}; fee={platformFee}; total={total}",
                    2000),
                CreatedAt = now
            });

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception)
        {
            await tx.RollbackAsync(ct);
            return SmartPaySettlementResult.Fail("حدث خطأ أثناء التسوية الذرية.");
        }

        // التجديد خارج معاملة الإيداع (مثل المسار اليدوي) مع تخطي عمولة التحصيل
        (int cycles, decimal toSub, decimal toWallet, DateTime? newExp) =
            await AllocateAfterCreditAsync(intent, actorUserId, ct);

        intent = await db.ClientPaymentIntents.FirstAsync(i => i.Id == intent.Id, ct);
        intent.CyclesApplied = cycles;
        intent.AllocatedToSubscription = toSub;
        intent.AllocatedToWallet = toWallet;
        intent.NewExpirationDate = newExp;
        await db.SaveChangesAsync(ct);

        Client? notifyClient = await db.Clients.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == intent.ClientId, ct);
        await notifications.NotifySmartPaySettledAsync(
            intent,
            notifyClient?.Name ?? notifyClient?.UserName,
            cycles,
            toSub,
            toWallet,
            newExp);

        return SmartPaySettlementResult.Ok(cycles, toSub, toWallet, newExp);
    }

    public async Task<SmartPaySettlementResult> MarkExpiredAsync(
        string billNo,
        string? rawEventJson,
        CancellationToken ct = default)
    {
        ClientPaymentIntent? intent = await db.ClientPaymentIntents
            .FirstOrDefaultAsync(i => i.ProviderBillNo == billNo, ct);
        if (intent == null)
        {
            return SmartPaySettlementResult.Fail("الفاتورة غير معروفة.");
        }

        if (intent.Status == ClientPaymentIntentStatus.Settled)
        {
            return SmartPaySettlementResult.Ok(
                intent.CyclesApplied,
                intent.AllocatedToSubscription,
                intent.AllocatedToWallet,
                intent.NewExpirationDate);
        }

        intent.Status = ClientPaymentIntentStatus.Expired;
        intent.SettledAt = DateTime.Now;

        ShamCashApiSettlementRecord? record = await db.ShamCashApiSettlementRecords
            .FirstOrDefaultAsync(r => r.ClientPaymentIntentId == intent.Id, ct);
        if (record == null)
        {
            record = new ShamCashApiSettlementRecord
            {
                ClientPaymentIntentId = intent.Id,
                CompanyNetworkId = intent.NetworkId,
                ProviderBillNo = billNo,
                RenewalNet = intent.RenewalNet ?? 0m,
                PlatformFee = intent.PlatformFee ?? 0m,
                TotalPaid = intent.ExpectedAmount,
                Currency = intent.Currency,
                CreatedAt = DateTime.Now
            };
            db.ShamCashApiSettlementRecords.Add(record);
        }

        record.Status = ShamCashApiSettlementStatus.Expired;
        record.RawEventJson = Truncate(rawEventJson, 8000);
        record.SettledAt = DateTime.Now;

        db.ShamCashApiAuditLogs.Add(new ShamCashApiAuditLog
        {
            Direction = "Webhook",
            Endpoint = "expired",
            BillNo = billNo,
            ClientPaymentIntentId = intent.Id,
            PayloadSummary = "bill expired",
            CreatedAt = DateTime.Now
        });

        await db.SaveChangesAsync(ct);
        return SmartPaySettlementResult.Fail("انتهت صلاحية فاتورة شام كاش.");
    }

    private async Task<(int Cycles, decimal ToSub, decimal ToWallet, DateTime? NewExp)> AllocateAfterCreditAsync(
        ClientPaymentIntent intent,
        string processorUserId,
        CancellationToken ct)
    {
        IPaymentSettlementOutcomeHandler handler =
            outcomeHandlers.FirstOrDefault(h => h.CanHandle(intent.Purpose))
            ?? throw new InvalidOperationException($"لا يوجد معالج تسوية للغرض {intent.Purpose}.");

        PaymentSettlementAllocation allocation =
            await handler.AllocateAsync(intent, processorUserId, ct);
        return (
            allocation.CyclesApplied,
            allocation.AllocatedToSubscription,
            allocation.AllocatedToWallet,
            allocation.NewExpirationDate);
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) ? value : value.Length <= max ? value : value[..max];
}
