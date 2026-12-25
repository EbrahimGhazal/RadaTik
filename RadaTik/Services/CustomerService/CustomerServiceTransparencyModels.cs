using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed record CustomerServiceTransparencyBrief
{
    public int ClientId { get; init; }
    public string ClientName { get; init; } = string.Empty;
    public string? UserName { get; init; }
    public bool IsActive { get; init; }
    public string AccountStatusLabel { get; init; } = string.Empty;
    public DateTime? AccountExpirationDate { get; init; }
    public string? ExpirationLabel { get; init; }
    public string? ProfileName { get; init; }
    public decimal? RenewalPriceWithVat { get; init; }
    public decimal WalletBalance { get; init; }
    public bool LiveReady { get; init; }
    public bool? IsConnected { get; init; }
    public string ConnectionLabel { get; init; } = string.Empty;
    public string? OfflineLabel { get; init; }
    public string? DiagnosisCauseLabel { get; init; }
    public string? DiagnosisConfidenceLabel { get; init; }
    public string? DiagnosisSummary { get; init; }
    public string? DiagnosisSuggestedAction { get; init; }
    public string? SuggestedMaintenanceLabel { get; init; }
    public decimal? SuggestedEstimateSyp { get; init; }
    public IReadOnlyList<CustomerServicePriceQuote> PriceQuotes { get; init; } = [];
    public int? OpenMaintenanceId { get; init; }
    public string? OpenMaintenanceStatus { get; init; }
    public int? OpenSpeedChangeId { get; init; }
    public string GuidanceArabic { get; init; } = string.Empty;
    public string CardArabic { get; init; } = string.Empty;
}

public sealed class CustomerServicePriceQuote
{
    public string Label { get; init; } = string.Empty;
    public decimal AmountSyp { get; init; }
    public bool IsSuggested { get; init; }
}
