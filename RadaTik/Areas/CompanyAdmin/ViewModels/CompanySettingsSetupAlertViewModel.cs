namespace RadaTik.Areas.CompanyAdmin.ViewModels;

public sealed class CompanySettingsSetupAlertViewModel
{
    public bool Show { get; init; }
    public bool HasPendingPartnerApprovals { get; init; }
    public int PendingApprovalsForMe { get; init; }
    public string SetupUrl { get; init; } = "/networkManager/companySettings/setup";
    public string ApprovalsUrl { get; init; } = "/networkManager/companySettings/ChangeRequests";
}
