using Microsoft.AspNetCore.Authorization;
using RadaTik.Data;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.MikroTikSync;
using RadaTik.Services.MaintenancePricing;
using RadaTik.Services.PricingPolicies;
using RadaTik.Services.CollectionPoint;
using RadaTik.Services.NewSubscriberWizard;
using RadaTik.Services.PricingPreview;
using RadaTik.Services.SectorRadio;
using RadaTik.Services.SystemAdminPricing;
using RadaTik.Helpers;
using RadaTik.Services.Traffic;
using RadaTik.Services.PublicStats;
using RadaTik.Services.Calibration;
using RadaTik.Services.Warehouse;

namespace RadaTik;

internal static class ServiceRegistrationExtensions
{
    public static IServiceCollection RegisterPricingServices(this IServiceCollection services)
    {
        services.AddScoped<IPricingService, PricingService>();
        services.AddScoped<IServicePricingPolicyCatalog, ServicePricingPolicyCatalog>();
        services.AddScoped<IPricingScenarioStrategy, FixedAmountPricingScenarioStrategy>();
        services.AddScoped<IPricingScenarioStrategy, PercentagePricingScenarioStrategy>();
        services.AddScoped<IFeaturePublicContentComposer, FeaturePublicContentComposer>();
        services.AddScoped<ICollectionCommissionPricingStrategy, PercentageCollectionCommissionPricingStrategy>();
        services.AddScoped<ICollectionCommissionPricingResolver, CollectionCommissionPricingResolver>();
        services.AddScoped<IRecurringServicePricingHandler, NetworkRecurringPricingHandler>();
        services.AddScoped<IRecurringServicePricingHandler, ServerRecurringPricingHandler>();
        services.AddScoped<IRecurringServicePricingHandler, SectorRecurringPricingHandler>();
        services.AddScoped<IRecurringServicePricingHandler, ReceiverRecurringPricingHandler>();
        services.AddScoped<IRecurringServicePricingHandler, ClientRecurringPricingHandler>();
        services.AddScoped<IRecurringServicePricingHandler, UserRecurringPricingHandler>();
        services.AddScoped<IRecurringServicePricingHandler, SpeedProfileRecurringPricingHandler>();
        services.AddScoped<IRecurringServicePricingHandler, WarehouseRecurringPricingHandler>();
        services.AddScoped<IRecurringServicePricingHandler, MoneyDiaryRecurringPricingHandler>();
        services.AddScoped<IRecurringServicePricingHandler, PayrollRecurringPricingHandler>();
        services.AddScoped<IRecurringServicePricingHandler, ErpRecurringPricingHandler>();
        services.AddScoped<IRecurringServicePricingHandler, MikroTikProgrammingRecurringPricingHandler>();
        foreach (AiAgentFeatureCatalog.Definition aiDef in AiAgentFeatureCatalog.All)
        {
            AiAgentFeatureCatalog.Definition captured = aiDef;
            services.AddScoped<IRecurringServicePricingHandler>(sp =>
                new AiAgentRecurringPricingHandler(
                    sp.GetRequiredService<ApplicationDbContext>(),
                    sp.GetRequiredService<ILogger<AiAgentRecurringPricingHandler>>(),
                    captured));
        }

        services.AddScoped<IRecurringServicePricingHandlerResolver, RecurringServicePricingHandlerResolver>();
        services.AddScoped<IReportPricingHandler, ReportPricingHandler>();
        services.AddScoped<IProfileTaxPricingHandler, ProfileTaxPricingHandler>();
        services.AddScoped<IMaintenanceCommissionPricingHandler, MaintenanceCommissionPricingHandler>();
        services.AddScoped<IPayrollWalletTransferCommissionPricingHandler, PayrollWalletTransferCommissionPricingHandler>();
        services.AddScoped<IStandaloneServicePricingHandlerResolver, StandaloneServicePricingHandlerResolver>();
        services.AddScoped<IServiceCatalogSnapshotProvider, ServiceCatalogSnapshotProvider>();
        services.AddScoped<ISenderCreationWorkflowStrategy, ImmediateSenderCreationWorkflowStrategy>();
        services.AddScoped<ISenderCreationWorkflowStrategy, ApprovalGatedSenderCreationWorkflowStrategy>();
        services.AddScoped<ISenderPricingOrchestrator, SenderPricingOrchestrator>();
        services.AddScoped<IUsageBasedSubscriptionChargeService, UsageBasedSubscriptionChargeService>();
        services.AddScoped<ICreatePricingPreviewService, CreatePricingPreviewService>();
        services.AddScoped<IPricingPreviewUnitsCounterStrategy, NetworksUnitsCounterStrategy>();
        services.AddScoped<IPricingPreviewUnitsCounterStrategy, ClientsUnitsCounterStrategy>();
        services.AddScoped<IPricingPreviewUnitsCounterStrategy, ReceiversUnitsCounterStrategy>();
        services.AddScoped<IPricingPreviewUnitsCounterStrategy, SectorsUnitsCounterStrategy>();
        services.AddScoped<IPricingPreviewUnitsCounterStrategy, ProfilesUnitsCounterStrategy>();
        services.AddScoped<IPricingPreviewUnitsCounterStrategy, MikroTikServersUnitsCounterStrategy>();
        services.AddScoped<IPricingPreviewUnitsCounterStrategy, EmployeesUnitsCounterStrategy>();
        services.AddScoped<ICollectionCommissionChargeService, CollectionCommissionChargeService>();
        services.AddScoped<IMaintenancePricingService, MaintenancePricingService>();
        services.AddScoped<IMaintenancePricingScopeStrategy, MainMaintenancePricingScopeStrategy>();
        services.AddScoped<IMaintenancePricingScopeStrategy, CurrentMaintenancePricingScopeStrategy>();
        services.AddScoped<IMaintenanceBillingService, MaintenanceBillingService>();
        services.AddScoped<ISubscriberInstallationInvoiceService, SubscriberInstallationInvoiceService>();
        services.AddScoped<ICompanyBusinessSummaryService, CompanyBusinessSummaryService>();
        services.AddScoped<Services.Dashboard.IDashboardLiveConnectionInsightsService, Services.Dashboard.DashboardLiveConnectionInsightsService>();
        services.AddScoped<Services.SystemAdmin.ISystemAdminDashboardQueryService, Services.SystemAdmin.SystemAdminDashboardQueryService>();
        services.AddScoped<Services.Dashboard.ICompanyAdminDashboardQueryService, Services.Dashboard.CompanyAdminDashboardQueryService>();
        services.AddScoped<IErpSummaryService, ErpSummaryService>();
        services.AddScoped<IErpReportService, ErpReportService>();
        services.AddScoped<IErpNotificationService, ErpNotificationService>();
        services.AddScoped<IErpDossierService, ErpDossierService>();
        services.AddScoped<ISubscriberActivityService, SubscriberActivityService>();
        services.AddScoped<IMaintenanceEmployeeTaskService, MaintenanceEmployeeTaskService>();
        services.AddScoped<EmployeeRewardPenaltyService>();
        services.AddScoped<AccountingPeriodCloseService>();
        services.AddScoped<ICompanyAccountingService, CompanyAccountingService>();
        services.AddScoped<ZakatPeriodPostingService>();
        services.AddScoped<Services.CompanySettings.CompanySettingsService>();
        services.AddScoped<IFinancialPostingService, FinancialPostingService>();
        services.AddScoped<IFinancialStatementService, FinancialStatementService>();
        services.AddScoped<IErpCustomerLinkService, ErpCustomerLinkService>();
        services.AddScoped<IWarehouseMaterialInvoiceLedgerService, WarehouseMaterialInvoiceLedgerService>();
        services.AddScoped<IWarehouseMaterialInvoiceService, WarehouseMaterialInvoiceService>();
        services.AddScoped<MaterialInvoiceWalletService>();
        services.AddScoped<MaterialInvoiceAccountingService>();
        services.AddScoped<ICompanyWalletCashTransferService, CompanyWalletCashTransferService>();
        services.AddScoped<CashBoxExchangeService>();
        services.AddScoped<IFinancialReconciliationService, FinancialReconciliationService>();
        services.AddScoped<ICollectionPaymentService, CollectionPaymentService>();
        services.AddScoped<IOnboardingChecklistService, OnboardingChecklistService>();
        services.AddScoped<ICompanyLaunchWizardService, CompanyLaunchWizardService>();
        services.AddScoped<IWarehouseStockService, WarehouseStockService>();
        services.AddScoped<IWarehouseItemImageService, WarehouseItemImageService>();
        services.AddScoped<WarehouseItemCardLoader>();
        services.AddScoped<ICollectionPointReceivePaymentService, CollectionPointReceivePaymentService>();
        services.AddScoped<ICollectionPointRenewalOrchestrator, CollectionPointRenewalOrchestrator>();
        services.AddScoped<ICollectionPointTopUpOrchestrator, CollectionPointTopUpOrchestrator>();
        services.AddScoped<ISystemAdminPricingReadinessService, SystemAdminPricingReadinessService>();
        services.AddScoped<PrivateSubscriberSetupOrchestrator>();
        services.AddScoped<CompanyProfileCatalogService>();
        services.AddScoped<ICompanyProfileCatalogService>(sp => sp.GetRequiredService<CompanyProfileCatalogService>());
        services.AddScoped<Services.Profiles.IProfileListQueryService, Services.Profiles.ProfileListQueryService>();
        services.AddScoped<Services.Profiles.IProfileImportPreviewService, Services.Profiles.ProfileImportPreviewService>();
        services.AddScoped<Services.Profiles.IProfileCompanyWalletService, Services.Profiles.ProfileCompanyWalletService>();
        services.AddScoped<Services.Profiles.IProfileBulkPricingService, Services.Profiles.ProfileBulkPricingService>();
        services.AddScoped<Services.Profiles.IProfileSubscriberVisibilityService, Services.Profiles.ProfileSubscriberVisibilityService>();
        services.AddScoped<Services.PriceOffers.ICompanyPriceOfferService, Services.PriceOffers.CompanyPriceOfferService>();
        services.AddScoped<Services.PriceOffers.IClientPriceOfferPortalService, Services.PriceOffers.ClientPriceOfferPortalService>();
        services.AddScoped<Services.PriceOffers.IClientPriceOfferJoinService, Services.PriceOffers.ClientPriceOfferJoinService>();
        services.AddScoped<Services.PriceOffers.IPriceOfferImageService, Services.PriceOffers.PriceOfferImageService>();
        // PriceOffersBackgroundService is registered with the other hosted workers.
        services.AddScoped<Services.Profiles.IProfileFormViewDataService, Services.Profiles.ProfileFormViewDataService>();
        services.AddScoped<Services.Profiles.IProfileMikroTikSyncOrchestrator, Services.Profiles.ProfileMikroTikSyncOrchestrator>();
        services.AddScoped<Services.Clients.IClientApplicationServices, Services.Clients.ClientApplicationServices>();
        services.AddScoped<NewSubscriberWizardOrchestrator>();
        services.AddScoped<SubscriberInstallationWarehouseLinkService>();
        services.AddScoped<ICompanyPayrollService, CompanyPayrollService>();
        services.AddScoped<PayrollWithdrawalRequestService>();
        services.AddScoped<PayrollMonthEndAccrualService>();
        services.AddScoped<EmployeeWalletTopUpCommissionService>();
        services.AddScoped<EmployeeWalletFundingService>();
        services.AddScoped<EmployeeWalletTopUpService>();
        services.AddScoped<IClientOperationsHubService, ClientOperationsHubService>();
        services.AddScoped<CompanyHrIntegrationService>();
        services.AddScoped<ICompanyMoneyDiaryService, CompanyMoneyDiaryService>();
        services.AddScoped<ICompanyFinancialHelper, CompanyFinancialService>();
        services.AddScoped<Services.Clients.IClientMikroTikRenewalService, Services.Clients.ClientMikroTikRenewalService>();
        services.AddScoped<Services.Clients.IClientMikroTikExpirationService, Services.Clients.ClientMikroTikExpirationService>();
        services.AddScoped<Services.Clients.IClientMikroTikLifecycleService, Services.Clients.ClientMikroTikLifecycleService>();
        services.AddScoped<Services.Clients.ISpeedChangeRequestExecutionService, Services.Clients.SpeedChangeRequestExecutionService>();
        services.AddScoped<Services.Clients.ITemporarySpeedScheduleService, Services.Clients.TemporarySpeedScheduleService>();
        services.AddScoped<Services.Clients.IRecurringSpeedScheduleService, Services.Clients.RecurringSpeedScheduleService>();
        services.AddScoped<Services.Clients.IClientPhoneDuplicateService, Services.Clients.ClientPhoneDuplicateService>();
        services.AddScoped<Services.Clients.IClientProvisioningService, Services.Clients.ClientProvisioningService>();
        services.AddSingleton<Services.Clients.IClientLiveConnectionStore, Services.Clients.ClientLiveConnectionStore>();
        services.AddScoped<Services.Clients.ClientLiveConnectionRefreshService>();
        services.AddScoped<Services.Clients.IClientLiveConnectionRefreshService>(sp =>
            sp.GetRequiredService<Services.Clients.ClientLiveConnectionRefreshService>());
        services.AddSingleton<Services.Clients.IClientIndexStatsService, Services.Clients.ClientIndexStatsService>();
        services.AddScoped<Services.Clients.IClientListQueryService, Services.Clients.ClientListQueryService>();
        services.AddScoped<Services.Clients.IClientPendingApprovalQueryService, Services.Clients.ClientPendingApprovalQueryService>();
        services.AddScoped<Services.Clients.IClientFormViewDataService, Services.Clients.ClientFormViewDataService>();
        services.AddScoped<Services.Clients.IClientContractService, Services.Clients.ClientContractService>();
        services.AddScoped<Services.Clients.IClientMembershipContractAcceptanceService, Services.Clients.ClientMembershipContractAcceptanceService>();
        services.AddScoped<Services.Clients.IClientImportOrchestrator, Services.Clients.ClientImportOrchestrator>();
        services.AddScoped<Services.Clients.IClientWalletTopUpService, Services.Clients.ClientWalletTopUpService>();
        services.AddScoped<Services.Clients.IClientSelfRenewalService, Services.Clients.ClientSelfRenewalService>();
        services.AddScoped<Services.Clients.IClientExpirationQueryService, Services.Clients.ClientExpirationQueryService>();
        services.AddScoped<Services.Clients.IClientFormLookupService, Services.Clients.ClientFormLookupService>();
        services.AddScoped<Services.Clients.IClientInfoFileImportService, Services.Clients.ClientInfoFileImportService>();
        services.AddScoped<Services.Clients.IClientVipPolicyService, Services.Clients.ClientVipPolicyService>();
        services.AddScoped<Services.Clients.ISubscriberFaultDiagnosisService, Services.Clients.SubscriberFaultDiagnosisService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceAssistantService, Services.CustomerService.CustomerServiceAssistantService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceAiContextLookupService, Services.CustomerService.CustomerServiceAiContextLookupService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceAiReplyDraftingService, Services.CustomerService.CustomerServiceAiReplyDraftingService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceAiEmployeeService, Services.CustomerService.CustomerServiceAiEmployeeService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceAiTeamService, Services.CustomerService.CustomerServiceAiTeamService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceTransparencyService, Services.CustomerService.CustomerServiceTransparencyService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceOpsService, Services.CustomerService.CustomerServiceOpsService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceSettingsSaveService, Services.CustomerService.CustomerServiceSettingsSaveService>();
        services.AddScoped<Services.CustomerService.ISocialPostComposerService, Services.CustomerService.SocialPostComposerService>();
        services.AddScoped<Services.CustomerService.ISocialPostCopyWriter, Services.CustomerService.SocialPostCopyWriter>();
        services.AddScoped<Services.CustomerService.ICustomerServiceSocialPostService, Services.CustomerService.CustomerServiceSocialPostService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceAiTechnicalReportService, Services.CustomerService.CustomerServiceAiTechnicalReportService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceAiStudyReportService, Services.CustomerService.CustomerServiceAiStudyReportService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceMikroTikScriptService, Services.CustomerService.CustomerServiceMikroTikScriptService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceAiWorkforceService, Services.CustomerService.CustomerServiceAiWorkforceService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceAiReportService, Services.CustomerService.CustomerServiceAiReportService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceAiDeskService, Services.CustomerService.CustomerServiceAiDeskService>();
        services.AddScoped<Services.CustomerService.ICustomerServiceAiCurriculumTrainingService, Services.CustomerService.CustomerServiceAiCurriculumTrainingService>();
        services.AddScoped<RenewalReminderOutboundService>();
        services.AddOptions<Services.CustomerService.CustomerServiceAiOptions>()
            .BindConfiguration(Services.CustomerService.CustomerServiceAiOptions.SectionName);
        services.AddHttpClient("CustomerServiceAi", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(90);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("RadaTik-CustomerServiceAi/1.0");
        });
        services.AddScoped<Services.Clients.IClientNationalIdImageService, Services.Clients.ClientNationalIdImageService>();
        services.AddScoped<Services.Sectors.ISectorExcelImportService, Services.Sectors.SectorExcelImportService>();
        services.AddScoped<Services.Receivers.IReceiverExcelImportService, Services.Receivers.ReceiverExcelImportService>();
        services.AddScoped<Services.Documents.ICompanyDocumentAppearanceService, Services.Documents.CompanyDocumentAppearanceService>();
        services.AddScoped<Services.Company.ICompanyClientPresenceService, Services.Company.CompanyClientPresenceService>();
        services.AddScoped<Services.Regulatory.IRegulatoryAccessService, Services.Regulatory.RegulatoryAccessService>();
        services.AddScoped<RadaTik.Filters.RegulatoryReadOnlyFilter>();
        services.AddScoped<Services.Clients.IClientPortalSelfRenewOrchestrator, Services.Clients.ClientPortalSelfRenewOrchestrator>();
        services.AddScoped<Services.Clients.IClientPortalTopUpRequestService, Services.Clients.ClientPortalTopUpRequestService>();
        services.AddScoped<Services.Payments.ISmartPaySettingsService, Services.Payments.SmartPaySettingsService>();
        services.AddScoped<Services.Payments.Channels.IPaymentChannel, Services.Payments.Channels.ShamCashManualPaymentChannel>();
        services.AddScoped<Services.Payments.Channels.IPaymentChannel, Services.Payments.Channels.ShamCashApiPaymentChannel>();
        services.AddScoped<Services.Payments.Channels.IPaymentChannelResolver, Services.Payments.Channels.PaymentChannelResolver>();
        services.AddScoped<Services.Payments.IShamCashManualProvider, Services.Payments.ShamCashManualProvider>();
        services.AddOptions<Services.Payments.ShamCash.ShamCashEpayOptions>()
            .BindConfiguration(Services.Payments.ShamCash.ShamCashEpayOptions.SectionName);
        services.AddHttpClient(Services.Payments.ShamCash.ShamCashEpayClient.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("RadaTik-ShamCashEpay/1.0");
        });
        services.AddScoped<Services.Payments.ShamCash.IShamCashEpayClient, Services.Payments.ShamCash.ShamCashEpayClient>();
        services.AddScoped<Services.Payments.ShamCash.IShamCashApiSettlementService, Services.Payments.ShamCash.ShamCashApiSettlementService>();
        services.AddScoped<Services.Payments.ShamCash.IShamCashApiRenewalService, Services.Payments.ShamCash.ShamCashApiRenewalService>();
        services.AddScoped<Services.Payments.Settlement.IPaymentSettlementOutcomeHandler, Services.Payments.Settlement.WalletDepositSettlementHandler>();
        services.AddScoped<Services.Payments.Settlement.IPaymentSettlementOutcomeHandler, Services.Payments.Settlement.AutoAllocateSettlementHandler>();
        services.AddScoped<Services.Payments.IClientPaymentIntentService, Services.Payments.ClientPaymentIntentService>();
        services.AddScoped<Services.Payments.IPaymentSettlementService, Services.Payments.PaymentSettlementService>();
        services.AddScoped<Services.Payments.ICollectionCommissionEstimateService, Services.Payments.CollectionCommissionEstimateService>();
        services.AddScoped<Services.ClientPortal.IClientPortalNotificationService, Services.ClientPortal.ClientPortalNotificationService>();
        services.AddScoped<Services.ClientPortal.IClientPortalHomeQueryService, Services.ClientPortal.ClientPortalHomeQueryService>();
        services.AddScoped<Services.ClientPortal.IClientPortalRenewalPageService, Services.ClientPortal.ClientPortalRenewalPageService>();
        services.AddScoped<Services.CollectionPoint.ICollectionPointTopUpApprovalService, Services.CollectionPoint.CollectionPointTopUpApprovalService>();
        services.AddScoped<Services.Notifications.IUserNotificationInboxService, Services.Notifications.UserNotificationInboxService>();
        services.AddScoped<Services.JoinRequests.IJoinRequestNotificationDecisionService, Services.JoinRequests.JoinRequestNotificationDecisionService>();
        services.AddScoped<Services.Notifications.INotificationRequestDecisionService, Services.Notifications.NotificationRequestDecisionService>();
        services.AddScoped<Services.Profiles.IProfileImportPricingService, Services.Profiles.ProfileImportPricingService>();
        services.AddScoped<Services.Profiles.IProfileExcelImportService, Services.Profiles.ProfileExcelImportService>();
        services.AddScoped<Services.Approvals.IEmployeeServiceApprovalRequestService, Services.Approvals.EmployeeServiceApprovalRequestService>();
        services.AddScoped<IClientRenewalGuardService, ClientRenewalGuardService>();
        services.AddScoped<NetworkSubscriptionRenewalProcessor>();
        services.AddScoped<IWalletTopUpSubscriptionResumeService, WalletTopUpSubscriptionResumeService>();
        services.AddScoped<ICompanyWalletOnboardingFundingService, CompanyWalletOnboardingFundingService>();
        return services;
    }

    public static IServiceCollection RegisterApplicationServices(this IServiceCollection services)
    {
        // Elevation: Open-Meteo (primary) + OpenTopoData (fallback). Do not use api.open-elevation.com
        // — its public TLS certificate has repeatedly expired/failed and is outside our control.
        services.AddHttpClient("OpenMeteoElevation", client =>
        {
            client.BaseAddress = new Uri("https://api.open-meteo.com/");
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("RadatikElevation/1.0");
        });
        services.AddHttpClient("OpenTopoData", client =>
        {
            client.BaseAddress = new Uri("https://api.opentopodata.org/");
            client.Timeout = TimeSpan.FromSeconds(45);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("RadatikElevation/1.0");
        });
        services.AddHttpClient("Overpass", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(90);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("RadatikLOS/1.0");
        });
        services.AddScoped<ILineOfSightAnalysisService, LineOfSightAnalysisService>();
        services.AddSingleton<ICalibrationSessionStore, CalibrationSessionStore>();
        services.AddScoped<ICalibrationScenarioService, CalibrationScenarioService>();
        services.AddMikroTikServices();
        services.AddScoped<IRequestNotificationService, RequestNotificationService>();
        services.AddScoped<Services.Auth.ILoginIdentityResolver, Services.Auth.LoginIdentityResolver>();
        services.AddScoped<Services.Auth.TwoFactorWhatsAppSender>();
        services.AddSingleton<Services.Auth.IPasswordResetGuard, Services.Auth.PasswordResetGuard>();
        services.AddSingleton<Services.Auth.IPasswordResetRoutingPolicy, Services.Auth.PasswordResetRoutingPolicy>();
        services.AddScoped<Services.Auth.IPasswordResetAudienceDirectory, Services.Auth.PasswordResetAudienceDirectory>();
        services.AddScoped<Services.Auth.IPasswordResetIdentityResolver, Services.Auth.PasswordResetIdentityResolver>();
        services.AddScoped<Services.Auth.IClientPortalCredentialAligner, Services.Auth.ClientPortalCredentialAligner>();
        services.AddScoped<Services.NetworkAccess.INetworkAccessService, Services.NetworkAccess.NetworkAccessService>();
        services.AddSingleton<Services.MikroTikProgramming.Composers.IScenarioScriptComposer, Services.MikroTikProgramming.Composers.PppoeScenarioComposer>();
        services.AddSingleton<Services.MikroTikProgramming.Composers.IScenarioScriptComposer, Services.MikroTikProgramming.Composers.HotspotScenarioComposer>();
        services.AddSingleton<Services.MikroTikProgramming.Composers.IScenarioScriptComposer, Services.MikroTikProgramming.Composers.IspEdgeScenarioComposer>();
        services.AddSingleton<Services.MikroTikProgramming.Composers.IScenarioScriptComposer, Services.MikroTikProgramming.Composers.BasicNatScenarioComposer>();
        services.AddSingleton<Services.MikroTikProgramming.Composers.IScenarioScriptComposer, Services.MikroTikProgramming.Composers.WifiRouterScenarioComposer>();
        services.AddSingleton<Services.MikroTikProgramming.Composers.IScenarioScriptComposer, Services.MikroTikProgramming.Composers.OfficeVlansScenarioComposer>();
        services.AddSingleton<Services.MikroTikProgramming.Composers.IScenarioScriptComposer, Services.MikroTikProgramming.Composers.MultiPppoeScenarioComposer>();
        services.AddSingleton<Services.MikroTikProgramming.Composers.IScenarioScriptComposer, Services.MikroTikProgramming.Composers.CapsManScenarioComposer>();
        services.AddSingleton<Services.MikroTikProgramming.Composers.IScenarioScriptComposer, Services.MikroTikProgramming.Composers.CustomScenarioComposer>();
        services.AddSingleton<Services.MikroTikProgramming.IRouterOsScriptGenerator, Services.MikroTikProgramming.RouterOsScriptGenerator>();
        services.AddScoped<Services.MikroTikProgramming.IMikroTikProgrammingService, Services.MikroTikProgramming.MikroTikProgrammingService>();
        services.AddScoped<IClientWalletTopUpApprovalService, ClientWalletTopUpApprovalService>();
        services.AddScoped<Services.Clients.IClientSelectedExportService, Services.Clients.ClientSelectedExportService>();
        services.AddScoped<Services.Clients.IClientRowSnapshotService, Services.Clients.ClientRowSnapshotService>();
        services.AddScoped<Services.Clients.IClientCredentialsCopyService, Services.Clients.ClientCredentialsCopyService>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddSingleton<ICurrencyHelper, CurrencyHelperAdapter>();
        services.AddSingleton<IBillingPeriodDateCalculator, BillingPeriodDateCalculatorAdapter>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentNetworkScope, CurrentNetworkScope>();
        services.AddScoped<INetworkScopeResolver, NetworkScopeResolver>();
        services.AddScoped<IUploadedFileAccess, UploadedFileAccess>();
        services.AddScoped<IPublicStatsService, PublicStatsService>();
        services.AddScoped<IPublicLandingStatsService, PublicLandingStatsService>();
        services.AddScoped<IFeatureAccessService, FeatureAccessService>();
        services.AddScoped<RadaTik.Navigation.ICompanySidebarNavBuilder, RadaTik.Navigation.CompanySidebarNavBuilder>();
        services.AddSingleton<IAuthorizationPolicyProvider, FeaturePolicyProvider>();
        services.AddScoped<IAuthorizationHandler, FeatureAuthorizationHandler>();
        return services;
    }

    public static IServiceCollection RegisterSectorRadioServices(this IServiceCollection services)
    {
        services.AddSingleton<ISectorRadioMetricsQueue, SectorRadioMetricsQueue>();
        services.AddScoped<ISectorRadioAdapter, MikroTikSectorRadioAdapter>();
        services.AddScoped<SectorRadioMetricsCollector>();
        return services;
    }

    public static IServiceCollection RegisterHostedServices(this IServiceCollection services, bool includeHostedServices = true)
    {
        if (!includeHostedServices)
        {
            return services;
        }

        services.AddHostedService<ExpiredAccountsBackgroundService>();
        services.AddHostedService<Services.Clients.TemporarySpeedRevertWorker>();
        services.AddHostedService<Services.Clients.RecurringSpeedWorker>();
        services.AddHostedService<MikroTikSyncBackgroundService>();
        services.AddHostedService<NetworkSubscriptionsBackgroundService>();
        services.AddHostedService<NetworkSubscriptionBillingBackgroundService>();
        services.AddHostedService<SubscriptionExpiryNotificationsBackgroundService>();
        services.AddHostedService<PayrollMonthEndBackgroundService>();
        services.AddHostedService<SectorRadioMetricsWorkerService>();
        services.AddHostedService<SectorRadioMetricsSchedulerService>();
        services.AddHostedService<Services.Clients.ClientLiveConnectionBackgroundService>();
        services.AddHostedService<ClientRenewalRemindersBackgroundService>();
        services.AddHostedService<CompanyWalletTopUpEscalationBackgroundService>();
        services.AddHostedService<Services.CustomerService.CustomerServiceProactiveBackgroundService>();
        services.AddHostedService<Services.Notifications.NativePushBackgroundService>();
        services.AddHostedService<Services.PriceOffers.PriceOffersBackgroundService>();
        return services;
    }

    public static IServiceCollection RegisterTrafficMonitoringServices(
        this IServiceCollection services,
        IWebHostEnvironment environment,
        bool includeHostedServices = true)
    {
        services.AddSignalR(options =>
        {
            options.ClientTimeoutInterval = TimeSpan.FromSeconds(120);
            options.HandshakeTimeout = TimeSpan.FromSeconds(30);
            options.KeepAliveInterval = TimeSpan.FromSeconds(15);
            options.MaximumReceiveMessageSize = 1024 * 1024;
            if (environment.IsDevelopment())
            {
                options.EnableDetailedErrors = true;
            }
        });
        services.AddSingleton<TrafficRateTracker>();
        services.AddSingleton<ITrafficInterfaceCatalogCache, TrafficInterfaceCatalogCache>();
        services.AddSingleton<ITrafficMonitoringCoordinator, TrafficMonitoringCoordinator>();
        services.AddSingleton<ITrafficServerCircuitBreaker, TrafficServerCircuitBreaker>();
        services.AddOptions<TrafficMonitoringOptions>()
            .BindConfiguration(TrafficMonitoringOptions.SectionName);
        services.AddOptions<TrafficAlertOptions>()
            .BindConfiguration(TrafficAlertOptions.SectionName)
            .Validate(
                o => o.AlertCheckIntervalMinutes is >= 1 and <= 30
                     && o.AlertSustainMinutes is >= 2 and <= 60,
                "Traffic alert timing options are out of range.")
            .ValidateOnStart();
        services.AddSingleton<TrafficAlertThresholdPolicy>();
        services.AddScoped<ITrafficAlertSettingsService, TrafficAlertSettingsService>();
        services.AddScoped<ITrafficInterfaceCatalogStore, TrafficInterfaceCatalogStore>();
        services.AddScoped<MikroTikTrafficSnapshotReader>();
        services.AddScoped<ClientPppSessionReadinessService>();
        services.AddScoped<ClientMonthlyDownloadService>();
        services.AddScoped<IClientDownloadCounterReader, MikroTikClientDownloadCounterReader>();
        services.AddScoped<ClientDownloadUsageSampler>();
        services.AddScoped<TrafficHistoryAggregateService>();
        if (includeHostedServices)
        {
            services.AddHostedService<TrafficBroadcastWorker>();
            services.AddHostedService<TrafficStatisticsSamplerWorker>();
            services.AddHostedService<ClientDownloadUsageSamplerWorker>();
            services.AddHostedService<TrafficRetentionPurgeWorker>();
            services.AddHostedService<TrafficThresholdAlertWorker>();
            services.AddHostedService<CalibrationRadioWorker>();
        }

        return services;
    }
}
