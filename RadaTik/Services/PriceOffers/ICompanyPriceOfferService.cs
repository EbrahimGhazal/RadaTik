using RadaTik.Models;

namespace RadaTik.Services.PriceOffers;

public sealed class PriceOfferProfileOption
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public decimal Price { get; init; }
    public string? ServerName { get; init; }
}

public sealed class PriceOfferClientOption
{
    public int Id { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public string? ProfileName { get; init; }
    public DateTime? AccountExpirationDate { get; init; }
    public DateTime? CreatedDate { get; init; }
    public bool IsVip { get; init; }
}

public sealed class PriceOfferCreateCommand
{
    public required CompanyPriceOfferScenario Scenario { get; init; }
    public required string Title { get; init; }
    public DateTime? StartsOn { get; init; }
    public DateTime? EndsOn { get; init; }
    public decimal? DiscountPercent { get; init; }
    public decimal? FixedAmountSyp { get; init; }
    public decimal? UnifiedPriceSyp { get; init; }
    public bool UsePercentTopUp { get; init; }
    public bool UsePercentPriceCut { get; init; }
    public bool ApplyToAllClients { get; init; }
    public int? ExpiryWindowDays { get; init; }
    public CompanyPriceOfferPrimaryAction? ActionMode { get; init; }
    public bool CreateSocialPost { get; init; } = true;
    public string? SocialTopic { get; init; }
    public string? SocialDetail { get; init; }
    public string? Reason { get; init; }
    public IReadOnlyList<int>? ClientIds { get; init; }
    public IReadOnlyList<int>? ProfileIds { get; init; }
    public bool ApplyImmediately { get; init; }
    public bool AutoApplyToNewSubscribers { get; init; }
    public bool AutoCloseRestorePrices { get; init; } = true;
    public bool AutoCloseUnsetVip { get; init; }
    public required string ActorUserId { get; init; }
    public string? ActorDisplayName { get; init; }
}

public sealed class PriceOfferOperationResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public int? OfferId { get; init; }
    /// <summary>مسار صورة للحذف من القرص بعد حذف العرض.</summary>
    public string? DeletedImagePath { get; init; }

    public static PriceOfferOperationResult Fail(string message) =>
        new() { Success = false, Message = message };

    public static PriceOfferOperationResult Ok(string message, int offerId) =>
        new() { Success = true, Message = message, OfferId = offerId };
}

public sealed class PriceOfferCreatePageModel
{
    public required PriceOfferScenarioTemplate Template { get; init; }
    public required int ScopeNetworkId { get; init; }
    public required string ScopeNetworkName { get; init; }
    public int? SuggestedExpiryWindowDays { get; init; }
    public IReadOnlyList<PriceOfferProfileOption> Profiles { get; init; } = [];
    public IReadOnlyList<PriceOfferClientOption> Clients { get; init; } = [];
}

public sealed class PriceOfferDetailsPageModel
{
    public required CompanyPriceOffer Offer { get; init; }
    public required PriceOfferScenarioTemplate Template { get; init; }
    public CompanyPriceOfferPrimaryAction EffectiveAction { get; init; }
    public IReadOnlyList<int> ClientIds { get; init; } = [];
    public IReadOnlyList<int> ProfileIds { get; init; } = [];
    public IReadOnlyList<PriceOfferClientOption> SelectedClients { get; init; } = [];
    public IReadOnlyList<PriceOfferProfileOption> SelectedProfiles { get; init; } = [];
    public PriceOfferImpactSummary Impact { get; init; } = new();
}

public sealed class PriceOfferImpactSummary
{
    public DateTime? WindowStart { get; init; }
    public DateTime? WindowEnd { get; init; }
    public int TargetedClients { get; init; }
    public int NewClientsInWindow { get; init; }
    public int RenewalsInWindow { get; init; }
    public int VipAmongTargeted { get; init; }
    public int TopUpCount { get; init; }
    public decimal TopUpTotalSyp { get; init; }
    public int ProfilesTouched { get; init; }
    public bool IsActiveWindow { get; init; }
    public int SeenByClients { get; init; }
    public int ConfirmedByClients { get; init; }
}

public sealed class PriceOfferAutomationBatchResult
{
    public int ClosedCount { get; init; }
    public int FailedCount { get; init; }
    public IReadOnlyList<string> Messages { get; init; } = [];
}

public interface ICompanyPriceOfferService
{
    Task<IReadOnlyList<CompanyPriceOffer>> ListAsync(int selectedNetworkId, CancellationToken ct = default);

    Task<PriceOfferCreatePageModel?> BuildCreatePageAsync(
        int selectedNetworkId,
        CompanyPriceOfferScenario scenario,
        int? expiryWindowDays = null,
        CancellationToken ct = default);

    Task<PriceOfferDetailsPageModel?> GetDetailsAsync(
        int selectedNetworkId,
        int offerId,
        CancellationToken ct = default);

    Task<PriceOfferOperationResult> CreateAsync(
        int selectedNetworkId,
        PriceOfferCreateCommand command,
        CancellationToken ct = default);

    Task<PriceOfferOperationResult> ApplyAsync(
        int selectedNetworkId,
        int offerId,
        string actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<PriceOfferOperationResult> CloseAsync(
        int selectedNetworkId,
        int offerId,
        bool restoreProfilePrices,
        bool unsetVip,
        string actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    /// <summary>يخفي العرض عن المشتركين (إغلاق بحفظ إعدادات الاسترجاع الافتراضية للعرض).</summary>
    Task<PriceOfferOperationResult> HideAsync(
        int selectedNetworkId,
        int offerId,
        string actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    /// <summary>يحذف العرض نهائياً من السجل (بعد إخفائه إن كان نشطاً).</summary>
    Task<PriceOfferOperationResult> DeleteAsync(
        int selectedNetworkId,
        int offerId,
        string actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    /// <summary>يغلق العروض النشطة التي تجاوزت EndsOn.</summary>
    Task<PriceOfferAutomationBatchResult> CloseExpiredOffersAsync(CancellationToken ct = default);

    /// <summary>يرسل/يكمل إشعارات عروض نشطة لم تصل بعد إلى مشتركي البوابة.</summary>
    Task<int> EnsureClientOfferNotificationsAsync(CancellationToken ct = default);

    /// <summary>يطبق عرض اشتراك جديد نشط على مشترك أُنشئ للتو إن وُجد.</summary>
    Task<PriceOfferOperationResult> TryApplyActiveNewSubscriberOfferAsync(
        int clientId,
        int networkId,
        string? actorUserId,
        CancellationToken ct = default);
}
