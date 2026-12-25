using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Helpers;
using RadaTik.Constants;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.PricingPreview;
using RadaTik.Services.SystemAdminPricing;
using RadaTik.ViewModels.Network;
using System;
using Microsoft.EntityFrameworkCore.Storage;

namespace RadaTik.Controllers
{

    [Authorize(Roles = "SystemAdministrator,NetworkAdministrator")]
    public partial class NetworkController : Controller
    {
        private const string NetworksFeatureKey = FeatureKeys.Networks;
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<NetworkController> _logger;
        private readonly IWebHostEnvironment _environment;
        private readonly IUsageBasedSubscriptionChargeService _usageSubscriptionChargeService;
        private readonly ICreatePricingPreviewService _pricingPreviewService;
        private readonly ICompanyWalletOnboardingFundingService _fundingService;

        public NetworkController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            ILogger<NetworkController> logger,
            IWebHostEnvironment environment,
            IUsageBasedSubscriptionChargeService usageSubscriptionChargeService,
            ICreatePricingPreviewService pricingPreviewService,
            ICompanyWalletOnboardingFundingService fundingService)
        {
            _context = context;
            _userManager = userManager;
            _logger = logger;
            _environment = environment;
            _usageSubscriptionChargeService = usageSubscriptionChargeService;
            _pricingPreviewService = pricingPreviewService;
            _fundingService = fundingService;
        }

        // GET: Network
        // مدير النظام: عرض الشبكات الرئيسية مع مدير الشركة والرصيد. مدير الشركة: عرض شبكته.
        public async Task<IActionResult> Index(string? status = null, string? q = null, string? scope = null)
        {
            bool isSysAdmin = User.IsInRole("SystemAdministrator");
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            const string ScopeSessionKey = "NetworkIndexScopeFilter";

            // Remember last selected scope filter in session (all/main/sub).
            if (!string.IsNullOrWhiteSpace(scope))
            {
                string normalizedScope = scope.Trim().ToLowerInvariant();
                if (normalizedScope is "all" or "main" or "sub")
                {
                    HttpContext.Session.SetString(ScopeSessionKey, normalizedScope);
                    scope = normalizedScope;
                }
                else
                {
                    scope = "all";
                }
            }
            else
            {
                scope = HttpContext.Session.GetString(ScopeSessionKey) ?? "all";
            }

            IQueryable<Network> query = _context.Networks
                .Where(n => n.ParentNetworkId == null)
                .Include(n => n.ChildNetworks)
                .Include(n => n.Clients)
                .Include(n => n.ManagerUser)
                .Include(n => n.Users);

            if (!isSysAdmin && user?.NetworkId.HasValue == true)
            {
                query = query.Where(n => n.Id == user.NetworkId.Value);
            }

            List<Network> all = await query.OrderBy(n => n.Name).ToListAsync();

            HashSet<string> naIds = new HashSet<string>();
            if (isSysAdmin)
            {
                IList<ApplicationUser> nas = await _userManager.GetUsersInRoleAsync("NetworkAdministrator");
                foreach (ApplicationUser u in nas)
                {
                    naIds.Add(u.Id);
                }
            }

            Dictionary<int, string> managerNames = new Dictionary<int, string>();
            foreach (Network? n in all)
            {
                string name = "-";
                if (n.ManagerUserId != null && n.ManagerUser != null)
                {
                    name = n.ManagerUser.FullName ?? n.ManagerUser.UserName ?? "-";
                }
                else if (isSysAdmin && n.Users != null)
                {
                    ApplicationUser? mgr = n.Users.FirstOrDefault(u => naIds.Contains(u.Id));
                    if (mgr != null)
                    {
                        name = mgr.FullName ?? mgr.UserName ?? "-";
                    }
                }
                managerNames[n.Id] = name;
            }

            ViewBag.TotalCompanies = all.Count;
            ViewBag.ActiveCompanies = all.Count(c => c.Status == NetworkStatus.Active);
            ViewBag.InactiveCompanies = all.Count(c => c.Status == NetworkStatus.Inactive);
            ViewBag.UnderConstructionCompanies = all.Count(c => c.Status == NetworkStatus.UnderConstruction);
            ViewBag.StatusFilter = string.IsNullOrEmpty(status) || status.Equals("All", StringComparison.OrdinalIgnoreCase) ? null : status;
            ViewBag.ManagerNames = managerNames;
            ViewBag.IsSystemAdmin = isSysAdmin;
            ViewBag.Query = q;
            ViewBag.ScopeFilter = scope;

            List<Network> companies = all;
            if (!string.IsNullOrEmpty(ViewBag.StatusFilter))
            {
                string sf = (string)ViewBag.StatusFilter;
                if (Enum.TryParse<NetworkStatus>(sf, ignoreCase: true, out NetworkStatus st))
                {
                    companies = companies.Where(c => c.Status == st).ToList();
                }
            }

            if (!string.IsNullOrWhiteSpace(q))
            {
                string term = q.Trim();
                companies = companies
                    .Where(c =>
                        (c.Name?.Contains(term, StringComparison.OrdinalIgnoreCase) == true) ||
                        (managerNames.TryGetValue(c.Id, out string? mgr) && mgr.Contains(term, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }

            return View(companies);
        }

        // GET: Network/Create — مدير النظام لا يمكنه إضافة شبكات
        public async Task<IActionResult> Create()
        {
            if (User.IsInRole("SystemAdministrator"))
            {
                return Forbid();
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            await PopulateNetworkPricingPreviewAsync(user);
            return View();
        }

        // GET: Network/Edit/5 — مدير النظام لا يمكنه تعديل بيانات الشبكة
        public async Task<IActionResult> Edit(int? id)
        {
            if (User.IsInRole("SystemAdministrator"))
            {
                return Forbid();
            }

            if (id == null)
            {
                return NotFound();
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null || !await NetworkHelper.IsNetworkAccessibleAsync(HttpContext, _context, user, id.Value))
            {
                return Forbid();
            }

            Network? network = await _context.Networks.FindAsync(id);
            if (network == null)
            {
                return NotFound();
            }

            NetworkViewModel model = new NetworkViewModel
            {
                Id = network.Id,
                Name = network.Name,
                Governorates = network.Governorates,
                LogoPath = network.LogoPath,
                Status = network.Status,
                Notes = network.Notes,
                IsMainCompanyNetwork = network.ParentNetworkId == null,
                DefaultUsdToSypExchangeRate = network.ParentNetworkId == null
                    ? network.DefaultUsdToSypExchangeRate
                    : null,
                DefaultMaterialInvoiceCurrency = network.ParentNetworkId == null
                    ? network.DefaultMaterialInvoiceCurrency
                    : PricingCurrency.SYP_New,
                VipDiscountPercent = network.ParentNetworkId == null ? network.VipDiscountPercent : 0m,
                VipGraceDays = network.ParentNetworkId == null ? network.VipGraceDays : 0,
                VipSkipAutoDisable = network.ParentNetworkId == null && network.VipSkipAutoDisable
            };

            if (network.ParentNetworkId.HasValue)
            {
                Network? parent = await _context.Networks.AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == network.ParentNetworkId.Value);
                model.DefaultUsdToSypExchangeRate = parent?.DefaultUsdToSypExchangeRate;
                model.DefaultMaterialInvoiceCurrency = parent?.DefaultMaterialInvoiceCurrency ?? PricingCurrency.SYP_New;
                model.VipDiscountPercent = parent?.VipDiscountPercent ?? 0m;
                model.VipGraceDays = parent?.VipGraceDays ?? 0;
                model.VipSkipAutoDisable = parent?.VipSkipAutoDisable ?? false;
            }

            return View(model);
        }
    }
}
