using RadaTik.Models;

namespace RadaTik.Services.MikroTik;

public sealed class MikroTikServerRenewalSummary
{
    public bool HasPricing { get; init; }
    public string PeriodLabel { get; init; } = "غير محدد";
    public int ActiveServers { get; init; }
    public int AdditionalServers { get; init; }
    public decimal UnitPriceSyp { get; init; }
    public decimal EstimatedAmountSyp { get; init; }
}

public sealed class MikroTikServerCreateCommand
{
    public required MikroTikServer Server { get; init; }
    public required int SelectedNetworkId { get; init; }
    public required string ActorUserId { get; init; }
}

public sealed class MikroTikServerCreateResult
{
    public bool Success { get; init; }
    public bool DuplicateEndpoint { get; init; }
    public bool PricingNotConfigured { get; init; }
    public bool InsufficientBalance { get; init; }
    public bool MissingCompanyNetwork { get; init; }
    public string? ErrorMessage { get; init; }
    public MikroTikServer? Created { get; init; }

    public static MikroTikServerCreateResult Ok(MikroTikServer created) =>
        new() { Success = true, Created = created };

    public static MikroTikServerCreateResult Fail(string message) =>
        new() { ErrorMessage = message };

    public static MikroTikServerCreateResult Duplicate() =>
        new()
        {
            DuplicateEndpoint = true,
            ErrorMessage = "يوجد بالفعل خادم بنفس اسم المضيف ونفس المنفذ في هذه الشبكة. غيّر المضيف أو المنفذ أو الشبكة."
        };
}
