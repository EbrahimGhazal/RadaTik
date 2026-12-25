using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.PricingPolicies;

namespace RadaTik.Services.Profiles;

public sealed class ProfileCompanyWalletService(
    ApplicationDbContext context,
    IProfileImportPricingService profileImportPricing)
    : ApplicationServiceBase(context), IProfileCompanyWalletService
{
    public Task<decimal> ResolveSystemProfileVatPercentageAsync(CancellationToken ct = default)
        => ResolveSystemProfileVatPercentageAsync(null, ct);

    public async Task<decimal> ResolveSystemProfileVatPercentageAsync(int? companyNetworkId, CancellationToken ct = default)
    {
        if (companyNetworkId.HasValue && companyNetworkId.Value > 0)
        {
            Network? network = await Db.Networks.AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == companyNetworkId.Value, ct);
            if (network != null)
            {
                int mainId = network.ParentNetworkId ?? network.Id;
                if (mainId != network.Id)
                {
                    network = await Db.Networks.AsNoTracking()
                        .FirstOrDefaultAsync(n => n.Id == mainId, ct) ?? network;
                }

                if (network.ProfilePriceTaxPercentage.HasValue)
                {
                    return ClampTax(network.ProfilePriceTaxPercentage.Value);
                }
            }
        }

        FeaturePricing? taxRow = await Db.FeaturePricings
            .AsNoTracking()
            .Where(p =>
                p.IsActive &&
                p.FeatureKey == FeatureKeys.ProfilePriceTax &&
                p.ChargeUnit == PricingChargeUnit.Flat &&
                p.BillingPeriod == PricingBillingPeriod.OneTime)
            .OrderByDescending(p => p.UpdatedAt)
            .ThenByDescending(p => p.Id)
            .FirstOrDefaultAsync(ct);

        if (taxRow == null)
        {
            return 15m;
        }

        return ClampTax(taxRow.AmountSYP);
    }

    public async Task<decimal> ChargeCompanyForProfileUnitsAsync(
        int companyNetworkId,
        string actorUserId,
        int unitsCount,
        string note,
        CancellationToken ct = default)
    {
        if (unitsCount <= 0)
        {
            return 0m;
        }

        ProfileImportChargeEstimate charge =
            await profileImportPricing.CalculateProfileChargeAsync(companyNetworkId, unitsCount, ct);
        if (charge.TotalCharge <= 0m)
        {
            return 0m;
        }

        Network? company = await Db.Networks
            .FirstOrDefaultAsync(n => n.Id == companyNetworkId && n.ParentNetworkId == null, ct);
        if (company == null)
        {
            return 0m;
        }

        if (company.Balance < charge.TotalCharge)
        {
            throw new InvalidOperationException(
                $"Insufficient company balance. Required={charge.TotalCharge}, Balance={company.Balance}");
        }

        decimal previousBalance = company.Balance;
        company.Balance -= charge.TotalCharge;

        Db.NetworkWalletTransactions.Add(new NetworkWalletTransaction
        {
            NetworkId = companyNetworkId,
            Type = NetworkWalletTransactionType.ServiceCharge,
            SignedAmount = -charge.TotalCharge,
            PreviousBalance = previousBalance,
            NewBalance = company.Balance,
            CreatedByUserId = actorUserId,
            CreatedAt = DateTime.Now,
            Notes = $"{note} | العدد: {unitsCount} | سعر الوحدة: {charge.UnitPrice:N2} ل.س.ج | الإجمالي: {charge.TotalCharge:N2} ل.س.ج"
        });

        await Db.SaveChangesAsync(ct);
        return charge.TotalCharge;
    }

    public async Task<int> ApplyVatPercentageToCompanyProfilesAsync(
        int companyNetworkId,
        decimal vatPercentage,
        string changedBy,
        string? reason = null,
        CancellationToken ct = default)
    {
        decimal tax = ClampTax(vatPercentage);
        List<int> scopeNetworkIds = await Db.Networks.AsNoTracking()
            .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
            .Select(n => n.Id)
            .ToListAsync(ct);

        if (scopeNetworkIds.Count == 0)
        {
            return 0;
        }

        List<Profile> profiles = await Db.Profiles
            .Where(p =>
                p.NetworkId.HasValue &&
                scopeNetworkIds.Contains(p.NetworkId.Value) &&
                p.VATPercentage != tax)
            .ToListAsync(ct);

        if (profiles.Count == 0)
        {
            return 0;
        }

        DateTime now = DateTime.Now;
        string changeReason = string.IsNullOrWhiteSpace(reason)
            ? "تحديث ضريبة البروفايل من إعدادات الشركة/النظام"
            : reason.Trim();
        if (changeReason.Length > 200)
        {
            changeReason = changeReason[..200];
        }

        string actor = string.IsNullOrWhiteSpace(changedBy) ? "System" : changedBy.Trim();
        foreach (Profile profile in profiles)
        {
            Db.ProfilePriceHistories.Add(new ProfilePriceHistory
            {
                ProfileId = profile.Id,
                OldPrice = profile.Price,
                NewPrice = profile.Price,
                OldVATPercentage = profile.VATPercentage,
                NewVATPercentage = tax,
                ChangeReason = changeReason,
                ChangeDate = now,
                ChangedBy = actor
            });
            profile.VATPercentage = tax;
            profile.UpdatedDate = now;
        }

        await Db.SaveChangesAsync(ct);
        return profiles.Count;
    }

    public async Task<int> ApplyCatalogVatToCompaniesWithoutOverrideAsync(
        decimal vatPercentage,
        string changedBy,
        CancellationToken ct = default)
    {
        decimal tax = ClampTax(vatPercentage);
        List<int> companyIds = await Db.Networks.AsNoTracking()
            .Where(n => n.ParentNetworkId == null && n.ProfilePriceTaxPercentage == null)
            .Select(n => n.Id)
            .ToListAsync(ct);

        int total = 0;
        foreach (int companyId in companyIds)
        {
            total += await ApplyVatPercentageToCompanyProfilesAsync(
                companyId,
                tax,
                changedBy,
                "تحديث ضريبة البروفايل الافتراضية من كتالوج الخدمات",
                ct);
        }

        return total;
    }

    private static decimal ClampTax(decimal tax)
    {
        if (tax < 0m)
        {
            return 0m;
        }

        if (tax > 100m)
        {
            return 100m;
        }

        return tax;
    }
}
