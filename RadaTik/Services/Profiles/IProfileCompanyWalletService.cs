namespace RadaTik.Services.Profiles;

public interface IProfileCompanyWalletService
{
    /// <summary>
    /// نسبة ضريبة البروفايل الافتراضية من كتالوج الخدمات (بدون تخصيص شركة).
    /// </summary>
    Task<decimal> ResolveSystemProfileVatPercentageAsync(CancellationToken ct = default);

    /// <summary>
    /// نسبة ضريبة البروفايل للشركة: تخصيص الشبكة إن وُجد، وإلا افتراضي الكتالوج.
    /// </summary>
    Task<decimal> ResolveSystemProfileVatPercentageAsync(int? companyNetworkId, CancellationToken ct = default);

    Task<decimal> ChargeCompanyForProfileUnitsAsync(
        int companyNetworkId,
        string actorUserId,
        int unitsCount,
        string note,
        CancellationToken ct = default);

    /// <summary>
    /// يحدّث VATPercentage لكل بروفايلات الشركة (والشبكات الفرعية) بالنسبة المعتمدة.
    /// </summary>
    Task<int> ApplyVatPercentageToCompanyProfilesAsync(
        int companyNetworkId,
        decimal vatPercentage,
        string changedBy,
        string? reason = null,
        CancellationToken ct = default);

    /// <summary>
    /// يحدّث بروفايلات الشركات التي ليس لديها تخصيص ضريبة (تعتمد افتراضي الكتالوج).
    /// </summary>
    Task<int> ApplyCatalogVatToCompaniesWithoutOverrideAsync(
        decimal vatPercentage,
        string changedBy,
        CancellationToken ct = default);
}
