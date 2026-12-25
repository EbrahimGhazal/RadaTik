using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using global::RadaTik.Security;

namespace RadaTik.Areas.ClientPortal.Controllers
{
    /// <summary>
    /// ClientPortal Area wrapper around existing client portal logic.
    /// Exposes the same controller under /clientPortal/{action}.
    /// </summary>
    [Area("ClientPortal")]
    [Authorize(Roles = RoleNames.Client)]
    public class ClientPortalController : global::RadaTik.Controllers.ClientPortalController
    {
        public ClientPortalController(
            global::RadaTik.Data.ApplicationDbContext context,
            Microsoft.AspNetCore.Identity.UserManager<global::RadaTik.Models.ApplicationUser> userManager,
            ILogger<global::RadaTik.Controllers.ClientPortalController> logger,
            global::RadaTik.Services.IRequestNotificationService requestNotificationService,
            global::RadaTik.Services.IMaintenanceBillingService maintenanceBillingService,
            global::RadaTik.Services.IClientRenewalGuardService clientRenewalGuardService,
            global::RadaTik.Services.ICollectionCommissionChargeService collectionCommissionChargeService,
            global::RadaTik.Services.Clients.IClientPortalSelfRenewOrchestrator clientPortalSelfRenew,
            IWebHostEnvironment environment,
            global::RadaTik.Services.IMaintenanceEmployeeTaskService maintenanceEmployeeTasks,
            global::RadaTik.Services.Clients.IClientVipPolicyService vipPolicy,
            global::RadaTik.Services.Clients.ISubscriberFaultDiagnosisService faultDiagnosis,
            global::RadaTik.Services.Company.ICompanyClientPresenceService clientPresence,
            global::RadaTik.Services.Clients.IClientPortalTopUpRequestService portalTopUpRequests,
            global::RadaTik.Services.ClientPortal.IClientPortalNotificationService portalNotifications,
            global::RadaTik.Services.ClientPortal.IClientPortalHomeQueryService portalHomeQuery,
            global::RadaTik.Services.ClientPortal.IClientPortalRenewalPageService portalRenewalPage,
            global::RadaTik.Services.CustomerService.ICustomerServiceAssistantService customerService,
            global::RadaTik.Services.ISubscriberActivityService subscriberActivity,
            global::RadaTik.Services.MikroTik.IMikroTikPppoeUserService? mikroTikService = null)
            : base(
                context,
                userManager,
                logger,
                requestNotificationService,
                maintenanceBillingService,
                clientRenewalGuardService,
                collectionCommissionChargeService,
                clientPortalSelfRenew,
                environment,
                maintenanceEmployeeTasks,
                vipPolicy,
                faultDiagnosis,
                clientPresence,
                portalTopUpRequests,
                portalNotifications,
                portalHomeQuery,
                portalRenewalPage,
                customerService,
                subscriberActivity,
                mikroTikService)
        {
        }
    }
}
