using RadaTik.Models;

namespace RadaTik.Services.PriceOffers;

public sealed class ClientPriceOfferCard
{
    public int OfferId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string ScenarioTitleAr { get; init; } = string.Empty;
    public string SummaryAr { get; init; } = string.Empty;
    public string BenefitAr { get; init; } = string.Empty;
    public string HowToBenefitAr { get; init; } = string.Empty;
    public string CtaLabelAr { get; init; } = string.Empty;
    public string CtaAction { get; init; } = "Index";
    public DateTime? StartsOn { get; init; }
    public DateTime? EndsOn { get; init; }
    /// <summary>false عندما يكون StartsOn في المستقبل (العرض يظهر للترويج رغم أن التطبيق قد بدأ).</summary>
    public bool HasStarted { get; init; } = true;
    public bool IsNearExpiry { get; init; }
    public bool IsConfirmed { get; init; }
    public bool HasJoined { get; init; }
    public bool HasScheduledJoin { get; init; }
    public DateTime? ScheduledActivateOn { get; init; }
    public bool CanJoinNow { get; init; }
    public string? ImageUrl { get; init; }
    public DateTime? ConfirmedAtUtc { get; init; }
    public DateTime? JoinedAtUtc { get; init; }
    public decimal? QuotedAmountDue { get; init; }
    public PriceOfferJoinFinanceStatus FinanceStatus { get; init; }
    public CompanyPriceOfferScenario Scenario { get; init; }
    public CompanyPriceOfferPrimaryAction ActionMode { get; init; }
}

public sealed class ClientPriceOfferPortalPage
{
    public IReadOnlyList<ClientPriceOfferCard> Offers { get; init; } = [];
    public int UnconfirmedCount { get; init; }
}

public interface IClientPriceOfferPortalService
{
    Task<ClientPriceOfferPortalPage> GetVisibleOffersAsync(Client client, CancellationToken ct = default);

    Task<(bool Ok, string Message)> AcknowledgeAsync(
        int clientId,
        int offerId,
        string? userId,
        bool confirmed,
        CancellationToken ct = default);
}
