using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.CollectionPoint;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using CompanySettingsEntity = RadaTik.Models.Business.CompanySettings;
using CompanyOwnershipType = RadaTik.Models.Business.CompanyOwnershipType;

namespace RadaTik.Services.Payments;

public sealed class SmartPayCompanyOptions
{
    public bool Enabled { get; init; }
    public SmartPayAllocationPolicy AllocationPolicy { get; init; } =
        SmartPayAllocationPolicy.AutoAllocate;
    public int IntentTtlMinutes { get; init; } = 60;
    public OverdueRenewalPolicy OverdueRenewalPolicy { get; init; } =
        OverdueRenewalPolicy.PayArrears;
    public bool UnifiedSubscriptionEndDayEnabled { get; init; }
    public int? UnifiedSubscriptionEndDay { get; init; }
    public int? UnifiedSubscriptionEndHour { get; init; }
    public int? UnifiedSubscriptionEndMinute { get; init; }
    public int CompanyNetworkId { get; init; }

    /// <summary>يوم الانتهاء الموحّد الفعّال (null إذا غير مفعّل أو غير صالح).</summary>
    public int? EffectiveUnifiedEndDay => EffectiveUnifiedEnd?.DayOfMonth;

    /// <summary>جدول يوم/ساعة الانتهاء الموحّد (null إذا غير مفعّل).</summary>
    public UnifiedSubscriptionEnd? EffectiveUnifiedEnd =>
        SubscriptionRenewalMath.EffectiveUnifiedEnd(
            UnifiedSubscriptionEndDayEnabled,
            UnifiedSubscriptionEndDay,
            UnifiedSubscriptionEndHour,
            UnifiedSubscriptionEndMinute);
}

public interface ISmartPaySettingsService
{
    Task<int?> ResolveCompanyNetworkIdAsync(int networkId, CancellationToken ct = default);

    Task<SmartPayCompanyOptions> GetOptionsForNetworkAsync(int networkId, CancellationToken ct = default);

    Task<SmartPayCompanyOptions> GetOrCreateOptionsAsync(int companyNetworkId, CancellationToken ct = default);

    Task SaveOptionsAsync(
        int companyNetworkId,
        bool enabled,
        SmartPayAllocationPolicy policy,
        int ttlMinutes,
        OverdueRenewalPolicy overdueRenewalPolicy,
        string? updatedByUserId,
        bool unifiedSubscriptionEndDayEnabled = false,
        int? unifiedSubscriptionEndDay = null,
        int? unifiedSubscriptionEndHour = null,
        int? unifiedSubscriptionEndMinute = null,
        CancellationToken ct = default);
}

public sealed class SmartPaySettingsService(ApplicationDbContext db) : ISmartPaySettingsService
{
    public async Task<int?> ResolveCompanyNetworkIdAsync(int networkId, CancellationToken ct = default)
    {
        var row = await db.Networks.AsNoTracking()
            .Where(n => n.Id == networkId)
            .Select(n => new { n.Id, n.ParentNetworkId })
            .FirstOrDefaultAsync(ct);
        if (row == null)
        {
            return null;
        }

        return row.ParentNetworkId ?? row.Id;
    }

    public async Task<SmartPayCompanyOptions> GetOptionsForNetworkAsync(int networkId, CancellationToken ct = default)
    {
        int? companyId = await ResolveCompanyNetworkIdAsync(networkId, ct);
        if (!companyId.HasValue)
        {
            return new SmartPayCompanyOptions();
        }

        return await GetOrCreateOptionsAsync(companyId.Value, ct);
    }

    public async Task<SmartPayCompanyOptions> GetOrCreateOptionsAsync(int companyNetworkId, CancellationToken ct = default)
    {
        CompanySettingsEntity? settings = await db.CompanySettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.CompanyNetworkId == companyNetworkId, ct);
        if (settings == null)
        {
            return new SmartPayCompanyOptions
            {
                CompanyNetworkId = companyNetworkId,
                Enabled = false,
                AllocationPolicy = SmartPayAllocationPolicy.AutoAllocate,
                IntentTtlMinutes = 60,
                OverdueRenewalPolicy = OverdueRenewalPolicy.PayArrears,
                UnifiedSubscriptionEndDayEnabled = false,
                UnifiedSubscriptionEndDay = null,
                UnifiedSubscriptionEndHour = null,
                UnifiedSubscriptionEndMinute = null
            };
        }

        int ttl = settings.SmartIntentTtlMinutes <= 0 ? 60 : settings.SmartIntentTtlMinutes;
        ttl = Math.Clamp(ttl, 5, 24 * 60);
        OverdueRenewalPolicy overdue = NormalizeOverduePolicy(settings.OverdueRenewalPolicy);
        int? unifiedDay = settings.UnifiedSubscriptionEndDay is >= 1 and <= 31
            ? settings.UnifiedSubscriptionEndDay
            : null;
        int? unifiedHour = settings.UnifiedSubscriptionEndHour is >= 0 and <= 23
            ? settings.UnifiedSubscriptionEndHour
            : null;
        int? unifiedMinute = settings.UnifiedSubscriptionEndMinute is >= 0 and <= 59
            ? settings.UnifiedSubscriptionEndMinute
            : null;

        return new SmartPayCompanyOptions
        {
            CompanyNetworkId = companyNetworkId,
            Enabled = settings.SmartPayEnabled,
            AllocationPolicy = settings.SmartPayAllocationPolicy,
            IntentTtlMinutes = ttl,
            OverdueRenewalPolicy = overdue,
            UnifiedSubscriptionEndDayEnabled = settings.UnifiedSubscriptionEndDayEnabled && unifiedDay.HasValue,
            UnifiedSubscriptionEndDay = unifiedDay,
            UnifiedSubscriptionEndHour = unifiedHour,
            UnifiedSubscriptionEndMinute = unifiedMinute
        };
    }

    public async Task SaveOptionsAsync(
        int companyNetworkId,
        bool enabled,
        SmartPayAllocationPolicy policy,
        int ttlMinutes,
        OverdueRenewalPolicy overdueRenewalPolicy,
        string? updatedByUserId,
        bool unifiedSubscriptionEndDayEnabled = false,
        int? unifiedSubscriptionEndDay = null,
        int? unifiedSubscriptionEndHour = null,
        int? unifiedSubscriptionEndMinute = null,
        CancellationToken ct = default)
    {
        ttlMinutes = Math.Clamp(ttlMinutes <= 0 ? 60 : ttlMinutes, 5, 24 * 60);
        overdueRenewalPolicy = NormalizeOverduePolicy(overdueRenewalPolicy);
        int? normalizedDay = unifiedSubscriptionEndDay is >= 1 and <= 31
            ? unifiedSubscriptionEndDay
            : null;
        int? normalizedHour = unifiedSubscriptionEndHour is >= 0 and <= 23
            ? unifiedSubscriptionEndHour
            : null;
        int? normalizedMinute = unifiedSubscriptionEndMinute is >= 0 and <= 59
            ? unifiedSubscriptionEndMinute
            : null;
        if (unifiedSubscriptionEndDayEnabled && !normalizedDay.HasValue)
        {
            throw new InvalidOperationException("عند تفعيل توحيد يوم الانتهاء يجب إدخال رقم يوم بين 1 و 31.");
        }

        if (unifiedSubscriptionEndDayEnabled)
        {
            normalizedHour ??= 23;
            normalizedMinute ??= 59;
        }

        CompanySettingsEntity? settings = await db.CompanySettings
            .FirstOrDefaultAsync(s => s.CompanyNetworkId == companyNetworkId, ct);
        if (settings == null)
        {
            settings = new CompanySettingsEntity
            {
                CompanyNetworkId = companyNetworkId,
                OwnershipType = CompanyOwnershipType.Sole,
                SetupCompleted = false,
                DistributionFeePercent = 0,
                CreatedAtUtc = DateTime.UtcNow
            };
            db.CompanySettings.Add(settings);
        }

        settings.SmartPayEnabled = enabled;
        settings.SmartPayAllocationPolicy = policy;
        settings.SmartIntentTtlMinutes = ttlMinutes;
        settings.OverdueRenewalPolicy = overdueRenewalPolicy;
        settings.UnifiedSubscriptionEndDayEnabled = unifiedSubscriptionEndDayEnabled && normalizedDay.HasValue;
        settings.UnifiedSubscriptionEndDay = normalizedDay;
        settings.UnifiedSubscriptionEndHour = normalizedHour;
        settings.UnifiedSubscriptionEndMinute = normalizedMinute;
        settings.UpdatedAtUtc = DateTime.UtcNow;
        settings.UpdatedByUserId = updatedByUserId;
        await db.SaveChangesAsync(ct);
    }

    private static OverdueRenewalPolicy NormalizeOverduePolicy(OverdueRenewalPolicy policy) =>
        policy is OverdueRenewalPolicy.OneMonthOnly or OverdueRenewalPolicy.PayArrears
            ? policy
            : OverdueRenewalPolicy.PayArrears;
}

public static class SmartPayPublicCode
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string Generate()
    {
        Span<char> chars = stackalloc char[6];
        for (int i = 0; i < chars.Length; i++)
        {
            chars[i] = Alphabet[Random.Shared.Next(Alphabet.Length)];
        }

        return $"RT-{new string(chars)}";
    }
}

public static class SmartPayScope
{
    public static async Task<List<int>> GetCompanyScopeNetworkIdsAsync(
        ApplicationDbContext db,
        int companyNetworkId,
        CancellationToken ct = default) =>
        await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(db, companyNetworkId);
}
