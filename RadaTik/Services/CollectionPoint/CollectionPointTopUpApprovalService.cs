using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Domain.Funding;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.CollectionPoint;

public sealed class CollectionPointTopUpApprovalService(
    ApplicationDbContext context,
    ILogger<CollectionPointTopUpApprovalService> logger) : ICollectionPointTopUpApprovalService
{
    public async Task<CollectionPointTopUpApprovalResult> ApproveSystemAdminAsync(
        int requestId,
        string processorUserId,
        string? adminNotes = null,
        CancellationToken ct = default)
    {
        CollectionPointTopUpRequest? req = await context.CollectionPointTopUpRequests
            .Include(r => r.PaymentMethod)
            .Include(r => r.CollectionPointAccount).ThenInclude(a => a!.User)
            .FirstOrDefaultAsync(r => r.Id == requestId, ct);

        if (req == null)
        {
            return CollectionPointTopUpApprovalResult.Missing();
        }

        ServiceResult eligibility = CollectionPointTopUpApprovalRules.CanApprove(req);
        if (!eligibility.IsSuccess)
        {
            return MapRuleFailure(eligibility.ErrorMessage);
        }

        if (req.CollectionPointAccount == null)
        {
            return CollectionPointTopUpApprovalResult.Fail(
                "لا يمكن الموافقة: حساب نقطة التحصيل المرتبط بالطلب غير موجود.");
        }

        try
        {
            await using IDbContextTransaction tx = await context.Database.BeginTransactionAsync(ct);

            DateTime now = DateTime.Now;
            CollectionPointAccount account = req.CollectionPointAccount;
            account.Balance += req.Amount;
            account.UpdatedAt = now;

            req.Status = CollectionPointTopUpStatus.Approved;
            req.ProcessedByUserId = processorUserId;
            req.ProcessedAt = now;
            req.AdminNotes = adminNotes?.Trim();

            await context.SaveChangesAsync(ct);

            if (req.PaymentMethodId.HasValue && CollectionPointTopUpApprovalRules.IsCashPayment(req.PaymentMethod))
            {
                CashBox? cashBox = await CashBoxHelper.GetOrCreateCashBoxAsync(
                    context, CashBoxOwnerType.SystemAdmin, 0);
                if (cashBox != null)
                {
                    bool alreadyDeposited = await context.CashBoxDeposits
                        .AnyAsync(d => d.CollectionPointTopUpRequestId == req.Id, ct);
                    if (!alreadyDeposited)
                    {
                        decimal balanceBeforeCash = CashBoxHelper.GetBalance(cashBox, PricingCurrency.SYP_New);
                        CashBoxHelper.ApplyDelta(cashBox, PricingCurrency.SYP_New, req.Amount);
                        cashBox.UpdatedAt = now;

                        context.CashBoxDeposits.Add(new CashBoxDeposit
                        {
                            CashBoxId = cashBox.Id,
                            Amount = req.Amount,
                            Currency = PricingCurrency.SYP_New,
                            DepositedAt = now,
                            DepositedByUserId = processorUserId,
                            PaymentMethodId = req.PaymentMethodId,
                            CollectionPointTopUpRequestId = req.Id,
                            Notes =
                                $"قبض كاش مقابل تغذية رصيد نقطة تحصيل: {account.User?.UserName ?? account.UserId} (طلب #{req.Id}) — مرجع: {req.ReferenceNumber}",
                            BalanceBefore = balanceBeforeCash,
                            BalanceAfter = CashBoxHelper.GetBalance(cashBox, PricingCurrency.SYP_New)
                        });

                        await context.SaveChangesAsync(ct);
                    }
                }
            }

            await tx.CommitAsync(ct);

            logger.LogInformation(
                "Approved collection-point top-up #{RequestId} for {UserName} amount {Amount}",
                requestId,
                account.User?.UserName,
                req.Amount);

            return CollectionPointTopUpApprovalResult.Ok(
                req.Amount,
                account.User?.UserName);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to approve collection-point top-up #{RequestId}", requestId);
            return CollectionPointTopUpApprovalResult.Fail(BuildApprovalErrorMessage(ex));
        }
    }

    public async Task<CollectionPointTopUpApprovalResult> RejectSystemAdminAsync(
        int requestId,
        string processorUserId,
        string? adminNotes = null,
        CancellationToken ct = default)
    {
        CollectionPointTopUpRequest? req = await context.CollectionPointTopUpRequests
            .FirstOrDefaultAsync(r => r.Id == requestId, ct);

        if (req == null)
        {
            return CollectionPointTopUpApprovalResult.Missing();
        }

        ServiceResult eligibility = CollectionPointTopUpApprovalRules.CanReject(req);
        if (!eligibility.IsSuccess)
        {
            return MapRuleFailure(eligibility.ErrorMessage);
        }

        req.Status = CollectionPointTopUpStatus.Rejected;
        req.ProcessedByUserId = processorUserId;
        req.ProcessedAt = DateTime.Now;
        req.AdminNotes = adminNotes?.Trim();
        await context.SaveChangesAsync(ct);

        return CollectionPointTopUpApprovalResult.Ok(req.Amount);
    }

    private static CollectionPointTopUpApprovalResult MapRuleFailure(string? message)
    {
        string text = message ?? "تعذر معالجة الطلب.";
        if (string.Equals(text, "الطلب لم يعد معلّقاً.", StringComparison.Ordinal))
        {
            return CollectionPointTopUpApprovalResult.Info(text);
        }

        return CollectionPointTopUpApprovalResult.Fail(text);
    }

    private static string BuildApprovalErrorMessage(Exception ex)
    {
        Exception? root = ex;
        while (root.InnerException != null)
        {
            root = root.InnerException;
        }

        string detail = root.Message;
        if (detail.Contains("Currency", StringComparison.OrdinalIgnoreCase)
            || detail.Contains("BalanceUsd", StringComparison.OrdinalIgnoreCase)
            || detail.Contains("Invalid column name", StringComparison.OrdinalIgnoreCase))
        {
            return "تعذر تنفيذ الموافقة: مخطط قاعدة البيانات ناقص. شغّل «dotnet ef database update» من مجلد المشروع ثم أعد المحاولة.";
        }

        return "تعذر تنفيذ الموافقة. تأكد من اكتمال ترحيلات قاعدة البيانات ثم أعد المحاولة.";
    }
}
