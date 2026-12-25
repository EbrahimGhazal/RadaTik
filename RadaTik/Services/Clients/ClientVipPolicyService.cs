using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

public sealed class ClientVipPolicyService(ApplicationDbContext db) : IClientVipPolicyService
{
    public async Task<CompanyVipPolicy> GetCompanyPolicyAsync(int? networkId, CancellationToken ct = default)
    {
        if (!networkId.HasValue || networkId.Value <= 0)
        {
            return CompanyVipPolicy.None;
        }

        int companyId = await CompanyFinancialHelper.ResolveCompanyNetworkIdAsync(db, networkId.Value, ct);
        Network? company = await db.Networks.AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == companyId, ct);
        if (company == null)
        {
            return CompanyVipPolicy.None;
        }

        return new CompanyVipPolicy(
            company.VipDiscountPercent,
            company.VipGraceDays,
            company.VipSkipAutoDisable);
    }

    public async Task<decimal> ApplyPackageDiscountAsync(decimal basePrice, Client client, CancellationToken ct = default)
    {
        CompanyVipPolicy policy = await GetCompanyPolicyAsync(client.NetworkId, ct);
        return ClientVipPricing.ApplyPackageDiscount(
            basePrice,
            client.IsVip,
            policy,
            client.VipBenefitKind,
            client.VipDiscountPercent);
    }

    public async Task<BillableInternetPackage> ResolveBillablePackageAsync(
        Client client,
        CancellationToken ct = default)
    {
        int? baseProfileId = await db.ClientTemporarySpeedSchedules.AsNoTracking()
            .Where(s => s.ClientId == client.Id && s.Status == ClientTemporarySpeedStatus.Active)
            .OrderByDescending(s => s.Id)
            .Select(s => (int?)s.OriginalProfileId)
            .FirstOrDefaultAsync(ct);

        if (baseProfileId is null or <= 0)
        {
            baseProfileId = await db.ClientRecurringSpeedSchedules.AsNoTracking()
                .Where(s => s.ClientId == client.Id
                            && s.Status == ClientRecurringSpeedStatus.Active
                            && s.IsCurrentlyApplied)
                .OrderByDescending(s => s.Id)
                .Select(s => (int?)s.OriginalProfileId)
                .FirstOrDefaultAsync(ct);
        }

        if (baseProfileId is int originalId && originalId > 0 && originalId != client.ProfileId)
        {
            var original = await db.Profiles.AsNoTracking()
                .Where(p => p.Id == originalId)
                .Select(p => new { p.Id, p.Name, p.Price, p.VATPercentage })
                .FirstOrDefaultAsync(ct);
            if (original != null)
            {
                return new BillableInternetPackage(
                    original.Id,
                    original.Name,
                    original.Price,
                    original.VATPercentage,
                    PricedFromBaseProfile: true);
            }
        }

        return new BillableInternetPackage(
            client.ProfileId,
            client.Profile?.Name,
            client.Profile?.Price ?? 0m,
            client.Profile?.VATPercentage ?? 0m,
            PricedFromBaseProfile: false);
    }

    public async Task<(decimal BasePrice, decimal VatAmount, decimal Total)> ApplyMonthlyPriceAsync(
        Client client,
        CancellationToken ct = default)
    {
        CompanyVipPolicy policy = await GetCompanyPolicyAsync(client.NetworkId, ct);
        BillableInternetPackage package = await ResolveBillablePackageAsync(client, ct);
        return ClientVipPricing.ApplyMonthlyPrice(
            package.Price,
            package.VatPercentage,
            client.IsVip,
            policy,
            client.VipBenefitKind,
            client.VipDiscountPercent);
    }

    public async Task<bool> IsProtectedFromAutoDisableAsync(Client client, DateTime now, CancellationToken ct = default)
    {
        if (!client.IsVip)
        {
            return false;
        }

        CompanyVipPolicy policy = await GetCompanyPolicyAsync(client.NetworkId, ct);
        return ClientVipPricing.IsProtectedFromAutoDisable(
            client.IsVip,
            client.AccountExpirationDate,
            policy,
            now,
            client.VipBenefitKind);
    }

    public async Task<bool> IsProtectedFromAutoDisableAsync(
        Client client,
        DateTime now,
        DateTime effectiveExpiration,
        CancellationToken ct = default)
    {
        if (!client.IsVip)
        {
            return false;
        }

        CompanyVipPolicy policy = await GetCompanyPolicyAsync(client.NetworkId, ct);
        return ClientVipPricing.IsProtectedFromAutoDisable(
            client.IsVip,
            effectiveExpiration,
            policy,
            now,
            client.VipBenefitKind);
    }
}
