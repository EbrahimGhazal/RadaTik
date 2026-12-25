using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.Payments.Settlement;

namespace RadaTik.Services.Payments;

public sealed class PaymentSettlementService(
    ApplicationDbContext db,
    IEnumerable<IPaymentSettlementOutcomeHandler> outcomeHandlers,
    IRequestNotificationService notifications)
    : IPaymentSettlementService
{

    public async Task<SmartPaySettlementResult> ApproveAsync(
        int intentId,
        string processorUserId,
        ClientWalletTopUpRecipientTarget expectedTarget,
        int? collectionPointAccountIdForCpTarget,
        decimal? confirmedAmount = null,
        string? adminNotes = null,
        CancellationToken ct = default)
    {
        ClientPaymentIntent? intent = await db.ClientPaymentIntents
            .Include(i => i.Client)
            .FirstOrDefaultAsync(i => i.Id == intentId, ct);

        if (intent == null)
        {
            return SmartPaySettlementResult.Fail("طلب الدفع غير موجود.");
        }

        if (intent.Status == ClientPaymentIntentStatus.Settled)
        {
            return SmartPaySettlementResult.Ok(
                intent.CyclesApplied,
                intent.AllocatedToSubscription,
                intent.AllocatedToWallet,
                intent.NewExpirationDate);
        }

        if (intent.Status != ClientPaymentIntentStatus.AwaitingReview)
        {
            return SmartPaySettlementResult.Fail("لا يمكن اعتماد طلب غير جاهز للمراجعة.");
        }

        if (intent.ExpiresAt <= DateTime.Now)
        {
            intent.Status = ClientPaymentIntentStatus.Expired;
            await db.SaveChangesAsync(ct);
            return SmartPaySettlementResult.Fail("انتهت صلاحية طلب الدفع.");
        }

        SmartPaySettlementResult? gate = ValidateProcessorTarget(
            intent, expectedTarget, collectionPointAccountIdForCpTarget);
        if (gate != null)
        {
            return gate;
        }

        if (string.IsNullOrWhiteSpace(intent.ProviderTxnId))
        {
            return SmartPaySettlementResult.Fail("لا يوجد رقم عملية شام كاش على الطلب.");
        }

        string? amountError = SmartPayAmountRules.Validate(
            intent.ExpectedAmount, confirmedAmount, adminNotes);
        if (amountError != null)
        {
            return SmartPaySettlementResult.Fail(amountError);
        }

        decimal amount = SmartPayAmountRules.Normalize(confirmedAmount!.Value);

        bool txnDup = await db.ClientPaymentIntents.AnyAsync(
            i => i.ProviderTxnId == intent.ProviderTxnId &&
                 i.Id != intent.Id &&
                 i.Status == ClientPaymentIntentStatus.Settled,
            ct);
        if (txnDup)
        {
            return SmartPaySettlementResult.Fail("رقم العملية مُعتمد مسبقاً على طلب آخر.");
        }

        if (intent.Client == null)
        {
            return SmartPaySettlementResult.Fail("تعذر العثور على المشترك.");
        }

        await using IDbContextTransaction tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            if (db.Database.IsRelational())
            {
                await db.Database.ExecuteSqlRawAsync(
                    "SELECT 1 FROM [Clients] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0}",
                    intent.ClientId);
                await db.Entry(intent.Client).ReloadAsync(ct);
            }

            // إعادة فحص الحالة داخل القفل
            await db.Entry(intent).ReloadAsync(ct);
            if (intent.Status == ClientPaymentIntentStatus.Settled)
            {
                await tx.RollbackAsync(ct);
                return SmartPaySettlementResult.Ok(
                    intent.CyclesApplied,
                    intent.AllocatedToSubscription,
                    intent.AllocatedToWallet,
                    intent.NewExpirationDate);
            }

            if (intent.Status != ClientPaymentIntentStatus.AwaitingReview)
            {
                await tx.RollbackAsync(ct);
                return SmartPaySettlementResult.Fail("تغيرت حالة الطلب أثناء المعالجة.");
            }

            DateTime now = DateTime.Now;
            Client client = intent.Client;
            decimal prevBalance = client.Balance;
            client.Balance += amount;
            client.LastUpdated = now;

            db.ClientTopUpTransactions.Add(new ClientTopUpTransaction
            {
                ClientId = client.Id,
                Amount = amount,
                PreviousBalance = prevBalance,
                NewBalance = client.Balance,
                SourceType = ClientTopUpSource.SmartPay,
                CreatedByUserId = processorUserId,
                CreatedAt = now,
                Notes = $"شام كاش الذكي {intent.PublicCode} — عملية {intent.ProviderTxnId} — مستلم {amount:N0}",
                NetworkId = expectedTarget == ClientWalletTopUpRecipientTarget.CompanyManager
                    ? intent.NetworkId
                    : null,
                CollectionPointAccountId = expectedTarget == ClientWalletTopUpRecipientTarget.CollectionPoint
                    ? intent.TargetCollectionPointAccountId
                    : null
            });

            intent.ConfirmedAmount = amount;
            intent.Status = ClientPaymentIntentStatus.Settled;
            intent.SettledAt = now;
            intent.ProcessedByUserId = processorUserId;
            string mergedNotes = SmartPayAmountRules.MergeAdminNotes(
                adminNotes,
                SmartPayAmountRules.BuildDifferenceNote(intent.ExpectedAmount, amount));
            if (!string.IsNullOrWhiteSpace(mergedNotes))
            {
                intent.AdminNotes = mergedNotes;
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception)
        {
            await tx.RollbackAsync(ct);
            return SmartPaySettlementResult.Fail("حدث خطأ أثناء اعتماد الدفعة.");
        }

        // التوزيع خارج معاملة الإيداع حتى لا تتشابك معاملات التجديد
        (int cycles, decimal toSub, decimal toWallet, DateTime? newExp) =
            await AllocateAfterCreditAsync(intent, processorUserId, ct);

        intent = await db.ClientPaymentIntents.FirstAsync(i => i.Id == intentId, ct);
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

    public async Task<SmartPaySettlementResult> RejectAsync(
        int intentId,
        string processorUserId,
        ClientWalletTopUpRecipientTarget expectedTarget,
        int? collectionPointAccountIdForCpTarget,
        string? adminNotes = null,
        CancellationToken ct = default)
    {
        ClientPaymentIntent? intent = await db.ClientPaymentIntents
            .FirstOrDefaultAsync(i => i.Id == intentId, ct);
        if (intent == null)
        {
            return SmartPaySettlementResult.Fail("طلب الدفع غير موجود.");
        }

        if (intent.Status != ClientPaymentIntentStatus.AwaitingReview)
        {
            return SmartPaySettlementResult.Fail("لا يمكن رفض طلب غير معلّق للمراجعة.");
        }

        SmartPaySettlementResult? gate = ValidateProcessorTarget(
            intent, expectedTarget, collectionPointAccountIdForCpTarget);
        if (gate != null)
        {
            return gate;
        }

        intent.Status = ClientPaymentIntentStatus.Rejected;
        intent.ProcessedByUserId = processorUserId;
        intent.SettledAt = DateTime.Now;
        if (!string.IsNullOrWhiteSpace(adminNotes))
        {
            intent.AdminNotes = adminNotes.Trim();
        }

        await db.SaveChangesAsync(ct);

        Client? client = await db.Clients.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == intent.ClientId, ct);
        await notifications.NotifySmartPayRejectedAsync(
            intent,
            client?.Name ?? client?.UserName);

        return SmartPaySettlementResult.Ok(0, 0, 0, null);
    }

    private async Task<(int Cycles, decimal ToSub, decimal ToWallet, DateTime? NewExp)> AllocateAfterCreditAsync(
        ClientPaymentIntent intent,
        string processorUserId,
        CancellationToken ct)
    {
        IPaymentSettlementOutcomeHandler handler = outcomeHandlers.FirstOrDefault(h => h.CanHandle(intent.Purpose))
            ?? throw new InvalidOperationException($"لا يوجد معالج تسوية للغرض {intent.Purpose}.");

        PaymentSettlementAllocation allocation =
            await handler.AllocateAsync(intent, processorUserId, ct);
        return (
            allocation.CyclesApplied,
            allocation.AllocatedToSubscription,
            allocation.AllocatedToWallet,
            allocation.NewExpirationDate);
    }

    private static SmartPaySettlementResult? ValidateProcessorTarget(
        ClientPaymentIntent intent,
        ClientWalletTopUpRecipientTarget expectedTarget,
        int? collectionPointAccountIdForCpTarget)
    {
        if (intent.RecipientTarget != expectedTarget)
        {
            return SmartPaySettlementResult.Fail("جهة معالجة الطلب غير مطابقة.");
        }

        if (expectedTarget == ClientWalletTopUpRecipientTarget.CollectionPoint)
        {
            if (!collectionPointAccountIdForCpTarget.HasValue ||
                intent.TargetCollectionPointAccountId != collectionPointAccountIdForCpTarget.Value)
            {
                return SmartPaySettlementResult.Fail("لا يمكنك معالجة هذا الطلب.");
            }
        }

        return null;
    }
}
