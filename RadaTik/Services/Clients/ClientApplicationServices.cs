using RadaTik.Services.Approvals;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PricingPreview;

namespace RadaTik.Services.Clients;

public sealed class ClientApplicationServices(
    IMikroTikPppoeUserService mikroTikPppoe,
    IMikroTikUserImportService mikroTikImport,
    IPermissionService permission,
    IUsageBasedSubscriptionChargeService usageCharge,
    ICreatePricingPreviewService pricingPreview,
    IRequestNotificationService notifications,
    IClientRenewalGuardService renewalGuard,
    ISubscriberInstallationInvoiceService subscriberInstallationInvoices,
    IClientOperationsHubService operationsHub,
    IClientMikroTikLifecycleService lifecycle,
    IClientProvisioningService provisioning,
    IClientListQueryService listQuery,
    IClientSelectedExportService selectedExport,
    IClientRowSnapshotService rowSnapshot,
    IClientCredentialsCopyService credentialsCopy,
    IClientPendingApprovalQueryService pendingApprovals,
    IEmployeeServiceApprovalRequestService employeeApprovals,
    IClientFormViewDataService formViewData,
    IClientContractService contract,
    IClientImportOrchestrator import,
    IClientWalletTopUpService walletTopUp,
    IClientSelfRenewalService selfRenewal,
    IClientExpirationQueryService expiration,
    IClientFormLookupService formLookup,
    IClientInfoFileImportService infoFileImport,
    ISubscriberFaultDiagnosisService faultDiagnosis,
    IClientNationalIdImageService nationalIdImages,
    ITemporarySpeedScheduleService temporarySpeed,
    IRecurringSpeedScheduleService recurringSpeed) : IClientApplicationServices
{
    public IMikroTikPppoeUserService MikroTikPppoe { get; } = mikroTikPppoe;
    public IMikroTikUserImportService MikroTikImport { get; } = mikroTikImport;
    public IPermissionService Permission { get; } = permission;
    public IUsageBasedSubscriptionChargeService UsageCharge { get; } = usageCharge;
    public ICreatePricingPreviewService PricingPreview { get; } = pricingPreview;
    public IRequestNotificationService Notifications { get; } = notifications;
    public IClientRenewalGuardService RenewalGuard { get; } = renewalGuard;
    public ISubscriberInstallationInvoiceService SubscriberInstallationInvoices { get; } = subscriberInstallationInvoices;
    public IClientOperationsHubService OperationsHub { get; } = operationsHub;
    public IClientMikroTikLifecycleService Lifecycle { get; } = lifecycle;
    public IClientProvisioningService Provisioning { get; } = provisioning;
    public IClientListQueryService ListQuery { get; } = listQuery;
    public IClientSelectedExportService SelectedExport { get; } = selectedExport;
    public IClientRowSnapshotService RowSnapshot { get; } = rowSnapshot;
    public IClientCredentialsCopyService CredentialsCopy { get; } = credentialsCopy;
    public IClientPendingApprovalQueryService PendingApprovals { get; } = pendingApprovals;
    public IEmployeeServiceApprovalRequestService EmployeeApprovals { get; } = employeeApprovals;
    public IClientFormViewDataService FormViewData { get; } = formViewData;
    public IClientContractService Contract { get; } = contract;
    public IClientImportOrchestrator Import { get; } = import;
    public IClientWalletTopUpService WalletTopUp { get; } = walletTopUp;
    public IClientSelfRenewalService SelfRenewal { get; } = selfRenewal;
    public IClientExpirationQueryService Expiration { get; } = expiration;
    public IClientFormLookupService FormLookup { get; } = formLookup;
    public IClientInfoFileImportService InfoFileImport { get; } = infoFileImport;
    public ISubscriberFaultDiagnosisService FaultDiagnosis { get; } = faultDiagnosis;
    public IClientNationalIdImageService NationalIdImages { get; } = nationalIdImages;
    public ITemporarySpeedScheduleService TemporarySpeed { get; } = temporarySpeed;
    public IRecurringSpeedScheduleService RecurringSpeed { get; } = recurringSpeed;
}
