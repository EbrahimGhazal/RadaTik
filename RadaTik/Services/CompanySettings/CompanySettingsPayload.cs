using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services.CompanySettings;

public sealed class CompanySettingsPayload
{
    public CompanyOwnershipType OwnershipType { get; set; } = CompanyOwnershipType.Sole;
    public decimal DistributionFeePercent { get; set; }
    public bool ZakatEnabledSyp { get; set; }
    public bool ZakatEnabledUsd { get; set; }
    public CompanyZakatBasis ZakatBasis { get; set; } = CompanyZakatBasis.PercentOfNetProfit;
    public decimal ZakatAmountOrRateSyp { get; set; }
    public decimal ZakatAmountOrRateUsd { get; set; }
    public CompanyZakatFrequency ZakatFrequency { get; set; } = CompanyZakatFrequency.Yearly;
    public List<CompanyPartnerPayloadItem> Partners { get; set; } = [];

    public bool ZakatEnabled => ZakatEnabledSyp || ZakatEnabledUsd;
}

public sealed class CompanyPartnerPayloadItem
{
    public string UserId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public decimal SharePercent { get; set; }
    public bool IsFounder { get; set; }
}

public sealed class CompanySettingsSnapshot
{
    public required Models.Business.CompanySettings Settings { get; init; }
    public required CompanyZakatPolicy Zakat { get; init; }
    public required IReadOnlyList<CompanyPartner> Partners { get; init; }
    public CompanySettingsChangeRequest? PendingChangeRequest { get; init; }
}

public sealed class CompanySettingsSubmitResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public bool AppliedImmediately { get; init; }
    public int? ChangeRequestId { get; init; }
    public bool SetupCompleted { get; init; }

    public static CompanySettingsSubmitResult OkImmediate(string message, bool setupCompleted) =>
        new() { Success = true, Message = message, AppliedImmediately = true, SetupCompleted = setupCompleted };

    public static CompanySettingsSubmitResult OkPending(string message, int changeRequestId) =>
        new()
        {
            Success = true,
            Message = message,
            AppliedImmediately = false,
            ChangeRequestId = changeRequestId,
            SetupCompleted = false
        };

    public static CompanySettingsSubmitResult Fail(string message) =>
        new() { Success = false, Message = message };
}
