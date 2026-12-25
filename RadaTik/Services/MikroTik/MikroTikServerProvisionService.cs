using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Domain.MikroTik;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.SystemAdminPricing;

namespace RadaTik.Services.MikroTik;

public sealed class MikroTikServerProvisionService(
    ApplicationDbContext db,
    IUsageBasedSubscriptionChargeService usageChargeService) : IMikroTikServerProvisionService
{
    private static readonly string FeatureKey = FeatureKeys.MikroTikServers;

    public async Task<(FeaturePricing? Initial, FeaturePricing? Renewal)> GetServerPricingAsync(
        CancellationToken ct = default)
    {
        List<FeaturePricing> pricingRows = await db.FeaturePricings
            .AsNoTracking()
            .Where(p =>
                p.IsActive &&
                p.FeatureKey == FeatureKey &&
                p.ChargeUnit == PricingChargeUnit.PerServer)
            .OrderByDescending(p => p.UpdatedAt)
            .ThenByDescending(p => p.Id)
            .ToListAsync(ct);

        FeaturePricing? initial = pricingRows.FirstOrDefault(p => p.BillingPeriod == PricingBillingPeriod.OneTime);
        FeaturePricing? renewal = pricingRows.FirstOrDefault(p => p.BillingPeriod != PricingBillingPeriod.OneTime);
        return (initial, renewal);
    }

    public async Task<MikroTikServerRenewalSummary> GetRenewalSummaryAsync(
        int selectedNetworkId,
        CancellationToken ct = default)
    {
        Network? selected = await db.Networks
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == selectedNetworkId, ct);
        int companyNetworkId = selected?.ParentNetworkId ?? selectedNetworkId;

        List<int> scopeNetworkIds = await db.Networks
            .AsNoTracking()
            .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
            .Select(n => n.Id)
            .ToListAsync(ct);

        int activeServersCount = await db.MikroTikServers
            .AsNoTracking()
            .CountAsync(s => s.IsActive && s.NetworkId.HasValue && scopeNetworkIds.Contains(s.NetworkId.Value), ct);

        int additionalServersCount = Math.Max(0, activeServersCount - 1);
        (FeaturePricing? _, FeaturePricing? renewalServerPricing) = await GetServerPricingAsync(ct);
        decimal renewalUnitPrice = renewalServerPricing != null
            ? WalletMath.CeilSyp(renewalServerPricing.AmountSYP)
            : 0m;

        return new MikroTikServerRenewalSummary
        {
            HasPricing = renewalServerPricing != null,
            PeriodLabel = renewalServerPricing != null
                ? PricingDisplay.BillingPeriodLabel(renewalServerPricing.BillingPeriod)
                : "غير محدد",
            ActiveServers = activeServersCount,
            AdditionalServers = additionalServersCount,
            UnitPriceSyp = renewalUnitPrice,
            EstimatedAmountSyp = WalletMath.CeilSyp(additionalServersCount * renewalUnitPrice)
        };
    }

    public async Task EnsureServerSubscriptionAsync(
        int companyNetworkId,
        PricingBillingPeriod renewalBillingPeriod,
        DateTime now,
        CancellationToken ct = default)
    {
        NetworkServiceSubscription? sub = await db.NetworkServiceSubscriptions
            .FirstOrDefaultAsync(s => s.NetworkId == companyNetworkId && s.FeatureKey == FeatureKey, ct);

        if (sub == null)
        {
            sub = new NetworkServiceSubscription
            {
                NetworkId = companyNetworkId,
                FeatureKey = FeatureKey,
                BillingPeriod = renewalBillingPeriod,
                StartAt = now,
                ExpiresAt = BillingPeriodDateCalculator.AddPeriod(now, renewalBillingPeriod),
                Status = NetworkServiceSubscriptionStatus.Active,
                CreatedAt = now,
                UpdatedAt = now
            };

            db.NetworkServiceSubscriptions.Add(sub);
            await db.SaveChangesAsync(ct);
            await usageChargeService.InitializeBaselineAsync(companyNetworkId, sub.Id, ct);
            return;
        }

        sub.BillingPeriod = renewalBillingPeriod;
        if (sub.ExpiresAt <= now)
        {
            sub.ExpiresAt = BillingPeriodDateCalculator.AddPeriod(now, renewalBillingPeriod);
        }

        sub.Status = NetworkServiceSubscriptionStatus.Active;
        sub.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
    }

    public async Task<MikroTikServerCreateResult> CreateAsync(
        MikroTikServerCreateCommand command,
        CancellationToken ct = default)
    {
        MikroTikServer mikrotikServer = command.Server;
        int selectedNetworkId = command.SelectedNetworkId;

        (FeaturePricing? initialServerPricing, FeaturePricing? renewalServerPricing) =
            await GetServerPricingAsync(ct);
        RecurringPricingPolicy recurringPolicy =
            RecurringPricingPolicyCodec.ReadFromPricings(initialServerPricing, renewalServerPricing);

        Network? selectedNetwork = await db.Networks
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == selectedNetworkId, ct);
        int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId;
        List<int> scopeNetworkIds = await db.Networks
            .AsNoTracking()
            .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
            .Select(n => n.Id)
            .ToListAsync(ct);

        ServiceResult<MikroTikServerEndpoint> endpointResult =
            MikroTikServerEndpoint.TryCreate(mikrotikServer.Host, mikrotikServer.Port);
        if (!endpointResult.IsSuccess)
        {
            return new MikroTikServerCreateResult { ErrorMessage = endpointResult.ErrorMessage };
        }

        MikroTikServerEndpoint endpoint = endpointResult.Value;
        bool exists = await db.MikroTikServers
            .AsNoTracking()
            .AnyAsync(s =>
                s.NetworkId == selectedNetworkId
                && s.Port == endpoint.Port
                && s.Host.ToLower() == endpoint.Host.ToLower(), ct);
        if (exists)
        {
            return MikroTikServerCreateResult.Duplicate();
        }

        int currentServersCount = await db.MikroTikServers
            .AsNoTracking()
            .CountAsync(s => s.IsActive && s.NetworkId.HasValue && scopeNetworkIds.Contains(s.NetworkId.Value), ct);
        MikroTikServerProvisionChargePolicy.Decision chargeDecision = MikroTikServerProvisionChargePolicy.Evaluate(
            currentServersCount,
            recurringPolicy.FreeInitialUnits,
            initialServerPricing,
            renewalServerPricing);

        if (chargeDecision.ShouldChargeNow && !chargeDecision.PricingConfigured)
        {
            return new MikroTikServerCreateResult
            {
                PricingNotConfigured = true,
                ErrorMessage = AppMessages.PricingNotConfigured
            };
        }

        Network? companyNetwork = await db.Networks
            .FirstOrDefaultAsync(n => n.Id == companyNetworkId && n.ParentNetworkId == null, ct);
        if (companyNetwork == null)
        {
            return new MikroTikServerCreateResult
            {
                MissingCompanyNetwork = true,
                ErrorMessage = "تعذر تحديد حساب الشركة الرئيسي."
            };
        }

        ServiceResult affordability = MikroTikServerProvisionChargePolicy.EnsureAffordable(
            companyNetwork.Balance,
            chargeDecision);
        if (!affordability.IsSuccess)
        {
            return new MikroTikServerCreateResult
            {
                InsufficientBalance = true,
                ErrorMessage = affordability.ErrorMessage ?? AppMessages.InsufficientBalance
            };
        }

        await using IDbContextTransaction tx = await db.Database.BeginTransactionAsync(ct);

        mikrotikServer.CreatedAt = DateTime.Now;
        mikrotikServer.UpdatedAt = DateTime.Now;
        if (string.IsNullOrWhiteSpace(mikrotikServer.Name))
        {
            mikrotikServer.Name = endpoint.Host;
        }

        mikrotikServer.NetworkId = selectedNetworkId;
        mikrotikServer.Host = endpoint.Host;
        mikrotikServer.Port = endpoint.Port;
        DateTime now = DateTime.Now;

        db.Add(mikrotikServer);
        await db.SaveChangesAsync(ct);

        if (renewalServerPricing != null && renewalServerPricing.BillingPeriod != PricingBillingPeriod.OneTime)
        {
            await EnsureServerSubscriptionAsync(
                companyNetworkId,
                renewalServerPricing.BillingPeriod,
                now,
                ct);
        }

        if (chargeDecision.ShouldChargeNow && chargeDecision.OneTimeChargeAmountSyp > 0)
        {
            decimal oneTimeChargeAmount = chargeDecision.OneTimeChargeAmountSyp;
            decimal previousBalance = companyNetwork.Balance;
            companyNetwork.Balance -= oneTimeChargeAmount;
            db.NetworkWalletTransactions.Add(new NetworkWalletTransaction
            {
                NetworkId = companyNetworkId,
                Type = NetworkWalletTransactionType.ServiceCharge,
                SignedAmount = -oneTimeChargeAmount,
                PreviousBalance = previousBalance,
                NewBalance = companyNetwork.Balance,
                CreatedByUserId = command.ActorUserId,
                CreatedAt = now,
                Notes =
                    $"إنشاء سيرفر إضافي: {mikrotikServer.Name} ({FeatureKey} / {PricingBillingPeriod.OneTime} / {PricingChargeUnit.PerServer})"
            });
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return MikroTikServerCreateResult.Ok(mikrotikServer);
    }
}
