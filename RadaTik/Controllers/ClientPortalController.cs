using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.ClientPortal;
using RadaTik.Services.Clients;
using RadaTik.Services.Company;
using RadaTik.Services.CustomerService;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PriceOffers;
using RadaTik.Services.Traffic;
using RadaTik.ViewModels.ClientPortal;

namespace RadaTik.Controllers
{
    /// <summary>
    /// بوابة العميل - صفحات خاصة بالعملاء (المشتركين)
    /// </summary>
    [Authorize(Roles = "Client")]
    public partial class ClientPortalController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<ClientPortalController> _logger;
        private readonly IMikroTikPppoeUserService? _mikroTikService;
        private readonly IRequestNotificationService _requestNotificationService;
        private readonly IMaintenanceBillingService _maintenanceBillingService;
        private readonly IClientRenewalGuardService _clientRenewalGuardService;
        private readonly ICollectionCommissionChargeService _collectionCommissionChargeService;
        private readonly IClientPortalSelfRenewOrchestrator _clientPortalSelfRenew;
        private readonly IWebHostEnvironment _environment;
        private readonly IMaintenanceEmployeeTaskService _maintenanceEmployeeTasks;
        private readonly IClientVipPolicyService _vipPolicy;
        private readonly ISubscriberFaultDiagnosisService _faultDiagnosis;
        private readonly ICompanyClientPresenceService _clientPresence;
        private readonly IClientPortalTopUpRequestService _portalTopUpRequests;
        private readonly IClientPortalNotificationService _portalNotifications;
        private readonly IClientPortalHomeQueryService _portalHomeQuery;
        private readonly IClientPortalRenewalPageService _portalRenewalPage;
        private readonly ICustomerServiceAssistantService _customerService;
        private readonly ISubscriberActivityService _subscriberActivity;

        public ClientPortalController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            ILogger<ClientPortalController> logger,
            IRequestNotificationService requestNotificationService,
            IMaintenanceBillingService maintenanceBillingService,
            IClientRenewalGuardService clientRenewalGuardService,
            ICollectionCommissionChargeService collectionCommissionChargeService,
            IClientPortalSelfRenewOrchestrator clientPortalSelfRenew,
            IWebHostEnvironment environment,
            IMaintenanceEmployeeTaskService maintenanceEmployeeTasks,
            IClientVipPolicyService vipPolicy,
            ISubscriberFaultDiagnosisService faultDiagnosis,
            ICompanyClientPresenceService clientPresence,
            IClientPortalTopUpRequestService portalTopUpRequests,
            IClientPortalNotificationService portalNotifications,
            IClientPortalHomeQueryService portalHomeQuery,
            IClientPortalRenewalPageService portalRenewalPage,
            ICustomerServiceAssistantService customerService,
            ISubscriberActivityService subscriberActivity,
            IMikroTikPppoeUserService? mikroTikService = null)
        {
            _context = context;
            _userManager = userManager;
            _logger = logger;
            _requestNotificationService = requestNotificationService;
            _maintenanceBillingService = maintenanceBillingService;
            _clientRenewalGuardService = clientRenewalGuardService;
            _collectionCommissionChargeService = collectionCommissionChargeService;
            _clientPortalSelfRenew = clientPortalSelfRenew;
            _environment = environment;
            _maintenanceEmployeeTasks = maintenanceEmployeeTasks;
            _vipPolicy = vipPolicy;
            _faultDiagnosis = faultDiagnosis;
            _clientPresence = clientPresence;
            _portalTopUpRequests = portalTopUpRequests;
            _portalNotifications = portalNotifications;
            _portalHomeQuery = portalHomeQuery;
            _portalRenewalPage = portalRenewalPage;
            _customerService = customerService;
            _subscriberActivity = subscriberActivity;
            _mikroTikService = mikroTikService;
        }

        private async Task<Client?> GetCurrentClientAsync()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user?.ClientId == null)
            {
                return null;
            }

            return await _context.Clients
                .Include(c => c.Profile)
                .Include(c => c.Receiver)
                    .ThenInclude(r => r!.Sector)
                .Include(c => c.MikroTikServer)
                .FirstOrDefaultAsync(c => c.Id == user.ClientId);
        }

        private async Task PopulateAssignableEmployeesAsync(int clientId, string? selectedUserId)
        {
            int? companyNetworkId = await _maintenanceEmployeeTasks.ResolveCompanyNetworkIdForClientAsync(clientId);
            if (!companyNetworkId.HasValue)
            {
                ViewBag.AssignableEmployees = new List<SelectListItem>();
                return;
            }

            ViewBag.AssignableEmployees = await _maintenanceEmployeeTasks.GetAssignableEmployeeSelectItemsAsync(
                companyNetworkId.Value,
                selectedUserId);
        }

        public async Task<IActionResult> Index(
            string? presence,
            DateOnly? day,
            string? month,
            DateOnly? from,
            DateOnly? to,
            CancellationToken ct = default)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك. قد يكون حسابك غير مرتبط بعقد اشتراك. يرجى التواصل مع الإدارة.";
                return RedirectToRoute("clientPortal-actions", new { action = "MyProfile" });
            }

            ClientPortalHomeDashboardData homeDashboard = await _portalHomeQuery.GetDashboardAsync(client, ct);
            ViewBag.PendingMaintenanceRequests = homeDashboard.PendingMaintenanceRequests;
            ViewBag.PendingSpeedChangeRequests = homeDashboard.PendingSpeedChangeRequests;
            ViewBag.HasLiveTraffic = homeDashboard.HasLiveTraffic;
            ViewBag.TrafficNetworkId = homeDashboard.TrafficNetworkId;
            ViewBag.TrafficServerId = homeDashboard.TrafficServerId;
            ViewBag.TrafficPppUser = homeDashboard.TrafficPppUser;

            SubscriberPresenceFilter.ResolvedWindow presenceWindow = SubscriberPresenceFilter.Resolve(
                presence,
                day,
                month,
                from,
                to);
            ViewBag.PresenceWindow = presenceWindow;
            ViewBag.PresenceActivity = await _subscriberActivity.GetSummaryAsync(
                client.Id,
                client.LastSeenOnlineUtc,
                presenceWindow.StartUtc,
                presenceWindow.EndUtc,
                presenceWindow.Label,
                presenceWindow.Mode,
                ct);

            ClientMonthlyDownloadService monthlySvc =
                HttpContext.RequestServices.GetRequiredService<ClientMonthlyDownloadService>();

            if (client.MikroTikServerId.HasValue
                && client.MikroTikServer != null
                && client.MikroTikServer.IsActive
                && !string.IsNullOrWhiteSpace(client.UserName))
            {
                try
                {
                    var readiness = HttpContext.RequestServices
                        .GetRequiredService<ClientPppSessionReadinessService>()
                        .Probe(client.MikroTikServer, client.UserName!);
                    if (readiness.SessionOnline)
                    {
                        await monthlySvc.ApplyRxSampleAsync(client.Id, readiness.RxBytes, ct);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Home usage sample skipped for client {ClientId}", client.Id);
                }
            }

            ClientCurrentMonthDailyUsage dailyUsage =
                await monthlySvc.GetCurrentMonthDailyAsync(client.Id, ct);
            ClientPortalHomeUsageViewModel homeUsage =
                ClientPortalHomeUsageViewModel.FromDaily(dailyUsage);
            ViewBag.HomeUsage = homeUsage;
            ViewBag.HomeUsageChartJson = System.Text.Json.JsonSerializer.Serialize(
                new ClientPortalHomeUsageChartDto
                {
                    Labels = homeUsage.DayLabels,
                    Values = homeUsage.DayValues,
                    Formatted = homeUsage.DayFormatted,
                    Unit = homeUsage.ChartUnit,
                    MonthLabel = homeUsage.MonthLabelAr,
                });

            try
            {
                IClientPriceOfferPortalService offerPortal =
                    HttpContext.RequestServices.GetRequiredService<IClientPriceOfferPortalService>();
                ViewBag.ClientPriceOffers = await offerPortal.GetVisibleOffersAsync(client, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Client price offers skipped on home for client {ClientId}", client.Id);
                ViewBag.ClientPriceOffers = new ClientPriceOfferPortalPage();
            }

            (_, _, decimal renewalTotal) = await _vipPolicy.ApplyMonthlyPriceAsync(client, ct);
            ViewBag.RenewalPriceWithVat = renewalTotal;

            return View(client);
        }
    }
}
