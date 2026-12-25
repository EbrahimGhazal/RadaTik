using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Data;
using RadaTik.Domain.Clients;
using RadaTik.Domain.CollectionPoint;
using RadaTik.Domain.Common;
using RadaTik.Domain.Funding;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services.MikroTik;
using RadaTik.Services.Payments;

namespace RadaTik.Services.Clients;

public sealed class ClientPortalSelfRenewOrchestrator(
    ApplicationDbContext context,
    IClientRenewalGuardService renewalGuardService,
    IMikroTikPppoeUserService mikroTikPppoe,
    ICollectionCommissionChargeService collectionCommissionChargeService,
    IClientVipPolicyService vipPolicy,
    ISmartPaySettingsService smartPaySettings)
    : ApplicationServiceBase(context), IClientPortalSelfRenewOrchestrator
{
    public async Task<ClientPortalSelfRenewOutcome> ExecuteAsync(
        ClientPortalSelfRenewCommand command,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(command.ActorUserId))
        {
            return ClientPortalSelfRenewOutcome.Fail(
                ClientPortalSelfRenewStatus.MissingActor,
                "يرجى تسجيل الدخول.");
        }

        string? exactRef = NormalizeExactReference(command.ExactReferenceNumber);
        if (!string.IsNullOrWhiteSpace(exactRef))
        {
            PaymentTransaction? existing = await Db.PaymentTransactions.AsNoTracking()
                .FirstOrDefaultAsync(p => p.ReferenceNumber == exactRef && p.ClientId == command.ClientId, ct);
            if (existing != null)
            {
                return ClientPortalSelfRenewOutcome.Success(
                    "تم تسجيل عملية الانضمام/التجديد مسبقاً بنفس المرجع. لم يُخصم مبلغ إضافي.",
                    existing.ReferenceNumber,
                    existing.AccountAmount > 0 ? existing.AccountAmount : existing.Amount);
            }
        }

        Client? client = await Db.Clients
            .Include(c => c.Profile)
            .FirstOrDefaultAsync(c => c.Id == command.ClientId, ct);
        if (client == null)
        {
            return ClientPortalSelfRenewOutcome.Fail(
                ClientPortalSelfRenewStatus.NotFound,
                "لم يتم العثور على الحساب",
                renewPage: false);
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

        DateTime now = DateTime.Now;
        bool fixedAmount = command.FixedAmountDue is > 0;
        int months = fixedAmount
            ? 1
            : SubscriptionRenewalMath.ResolveBillableMonths(client.AccountExpirationDate, now, policy);

        (decimal basePrice, decimal vatAmount, decimal pricedTotal) =
            await vipPolicy.ApplyMonthlyPriceAsync(client, ct);
        decimal amountDue = fixedAmount
            ? command.FixedAmountDue!.Value
            : pricedTotal * months;
        decimal vatPercentage = client.Profile?.VATPercentage ?? 0m;
        if (amountDue <= 0)
        {
            return ClientPortalSelfRenewOutcome.Fail(
                ClientPortalSelfRenewStatus.InvalidPrice,
                "لا يوجد سعر محدد للباقة. يرجى التواصل مع الإدارة.");
        }

        RenewalBlockResult renewalGuard = await renewalGuardService.CheckBlockingInvoicesAsync(client.Id, ct);
        if (!renewalGuard.CanRenew)
        {
            return ClientPortalSelfRenewOutcome.Fail(
                ClientPortalSelfRenewStatus.RenewalBlocked,
                $"لا يمكنك تجديد الاشتراك حالياً قبل تسديد جميع فواتير الصيانة المستحقة (عدد الفواتير: {renewalGuard.PendingInvoicesCount}، إجمالي المستحقات: {CurrencyHelper.FormatAmount(renewalGuard.TotalOutstanding, client.AccountCurrency)}).",
                maintenance: true);
        }

        ServiceResult affordability = WalletAffordability.EnsureCanAfford(
            client.Balance,
            amountDue,
            $"رصيد المحفظة غير كافٍ. المطلوب: {CurrencyHelper.FormatAmount(amountDue, client.AccountCurrency)} ({months} شهر)، ورصيدك: {CurrencyHelper.FormatAmount(client.Balance, client.AccountCurrency)}");
        if (!affordability.IsSuccess)
        {
            return ClientPortalSelfRenewOutcome.Fail(
                ClientPortalSelfRenewStatus.InsufficientBalance,
                affordability.ErrorMessage!);
        }

        if (!client.NetworkId.HasValue)
        {
            return ClientPortalSelfRenewOutcome.Fail(
                ClientPortalSelfRenewStatus.MissingNetwork,
                "لم يتم ربط حسابك بشبكة. يرجى التواصل مع الإدارة لتسوية المحفظة.");
        }

        IDbContextTransaction? tx = Db.Database.IsRelational()
            ? await Db.Database.BeginTransactionAsync(ct)
            : null;
        try
        {
            // قفل صف المشترك داخل المعاملة عند SQL Server لمنع سباق الرصيد
            if (Db.Database.IsRelational())
            {
                await Db.Database.ExecuteSqlRawAsync(
                    "SELECT 1 FROM [Clients] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {0}",
                    command.ClientId);
                await Db.Entry(client).ReloadAsync(ct);
                await Db.Entry(client).Reference(c => c.Profile).LoadAsync(ct);

                ServiceResult lockedAffordability = WalletAffordability.EnsureCanAfford(
                    client.Balance,
                    amountDue,
                    $"رصيد المحفظة غير كافٍ. المطلوب: {CurrencyHelper.FormatAmount(amountDue, client.AccountCurrency)}، ورصيدك: {CurrencyHelper.FormatAmount(client.Balance, client.AccountCurrency)}");
                if (!lockedAffordability.IsSuccess)
                {
                    await RollbackAsync(tx, ct);
                    return ClientPortalSelfRenewOutcome.Fail(
                        ClientPortalSelfRenewStatus.InsufficientBalance,
                        lockedAffordability.ErrorMessage!);
                }
            }

            if (!string.IsNullOrWhiteSpace(exactRef))
            {
                bool refExists = await Db.PaymentTransactions
                    .AnyAsync(p => p.ReferenceNumber == exactRef && p.ClientId == command.ClientId, ct);
                if (refExists)
                {
                    await RollbackAsync(tx, ct);
                    PaymentTransaction existing = await Db.PaymentTransactions.AsNoTracking()
                        .FirstAsync(p => p.ReferenceNumber == exactRef && p.ClientId == command.ClientId, ct);
                    return ClientPortalSelfRenewOutcome.Success(
                        "تم تسجيل عملية الانضمام/التجديد مسبقاً بنفس المرجع. لم يُخصم مبلغ إضافي.",
                        existing.ReferenceNumber,
                        existing.AccountAmount > 0 ? existing.AccountAmount : existing.Amount);
                }
            }

            decimal previousClientBalance = client.Balance;
            client.Balance -= amountDue;
            client.AccountExpirationDate = SubscriptionRenewalMath.ResolveNewExpiration(
                client.AccountExpirationDate,
                now,
                months,
                policy,
                unifiedEnd);
            client.LastRenewalDate = now.Date;
            client.LastUpdated = now;

            bool wasStopped = !client.IsActive;
            bool mikroTikSynced = string.IsNullOrEmpty(client.UserName);

            if (!string.IsNullOrEmpty(client.UserName))
            {
                await ClientServerPresenceHelper.RenewExpirationOnAllServersAsync(
                    Db,
                    mikroTikPppoe,
                    client,
                    client.AccountExpirationDate.Value,
                    ct);
                mikroTikSynced = true;
            }

            client.IsActive = true;
            client.ConnectionStatus = "مفعل";

            string referenceNumber = exactRef
                ?? BuildGeneratedReference(command.ReferencePrefix);
            if (referenceNumber.Length > 40)
            {
                referenceNumber = referenceNumber[..40];
            }

            string notes = string.IsNullOrWhiteSpace(command.Notes)
                ? "تجديد اشتراك من محفظة المشترك"
                : command.Notes.Trim();
            if (notes.Length > 500)
            {
                notes = notes[..500];
            }

            string operationType = string.IsNullOrWhiteSpace(command.OperationType)
                ? ClientRenewalMarkers.SelfRenewalOperationType
                : command.OperationType.Trim();
            if (operationType.Length > 40)
            {
                operationType = operationType[..40];
            }

            PaymentTransaction payment = new()
            {
                ClientId = client.Id,
                NetworkId = client.NetworkId,
                PaymentDate = DateTime.Now,
                ReceivedByUserId = command.ActorUserId,
                OperationType = operationType,
                ReferenceNumber = referenceNumber,
                Notes = notes,
                PreviousClientBalance = previousClientBalance,
                NewClientBalance = client.Balance,
                PreviousPointBalance = 0m,
                NewPointBalance = 0m
            };
            PaymentTransactionHelper.ApplyAccountWalletDebit(payment, amountDue, client.AccountCurrency);
            Db.PaymentTransactions.Add(payment);
            await Db.SaveChangesAsync(ct);

            if (!command.SkipCollectionCommissionCharge)
            {
                CollectionCommissionChargeResult walletResult =
                    await collectionCommissionChargeService.ChargeAfterPaymentRecordedAsync(
                        payment.Id,
                        payment.CollectionAmountSyp,
                        ct);
                if (!walletResult.Success)
                {
                    await RollbackAsync(tx, ct);
                    return ClientPortalSelfRenewOutcome.Fail(
                        ClientPortalSelfRenewStatus.CommissionFailed,
                        walletResult.ErrorMessage ?? "تعذر تحديث محفظة الشركة بعد التجديد. لم يُخصم المبلغ.");
                }
            }

            await CommitAsync(tx, ct);

            string amt = CurrencyHelper.FormatAmount(amountDue, client.AccountCurrency);
            string mtNote = mikroTikSynced
                ? "تمت مزامنة/تفعيل مايكروتيك."
                : "لا يوجد اسم مستخدم للمزامنة مع مايكروتيك.";
            string msg = wasStopped
                ? $"تم تجديد اشتراكك وإعادة تفعيل حسابك. تم خصم {amt}. الاشتراك حتى {client.AccountExpirationDate:yyyy/MM/dd}. {mtNote} أنت مجدّد هذا الشهر."
                : $"تم تجديد اشتراكك بنجاح. تم خصم {amt}. الاشتراك حتى {client.AccountExpirationDate:yyyy/MM/dd}. {mtNote} أنت مجدّد هذا الشهر.";
            return ClientPortalSelfRenewOutcome.Success(
                msg,
                referenceNumber,
                amountDue,
                mikroTikSynced: mikroTikSynced,
                renewedThisMonth: true);
        }
        catch (Exception ex)
        {
            await RollbackAsync(tx, ct);
            return ClientPortalSelfRenewOutcome.Fail(
                ClientPortalSelfRenewStatus.Error,
                MikroTikErrorFormatter.Format("حدث خطأ أثناء التجديد", ex.Message));
        }
        finally
        {
            if (tx != null)
            {
                await tx.DisposeAsync();
            }
        }
    }

    private static async Task CommitAsync(IDbContextTransaction? tx, CancellationToken ct)
    {
        if (tx != null)
        {
            await tx.CommitAsync(ct);
        }
    }

    private static async Task RollbackAsync(IDbContextTransaction? tx, CancellationToken ct)
    {
        if (tx != null)
        {
            await tx.RollbackAsync(ct);
        }
    }

    private static string? NormalizeExactReference(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        return trimmed.Length > 40 ? trimmed[..40] : trimmed;
    }

    private static string BuildGeneratedReference(string? prefix)
    {
        string p = string.IsNullOrWhiteSpace(prefix) ? "SELFREN" : prefix.Trim();
        if (p.Length > 16)
        {
            p = p[..16];
        }

        string referenceNumber = $"{p}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        return referenceNumber.Length > 40 ? referenceNumber[..40] : referenceNumber;
    }
}
