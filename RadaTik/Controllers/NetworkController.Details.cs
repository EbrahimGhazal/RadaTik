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

    public partial class NetworkController
    {

        // GET: Network/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null || !await NetworkHelper.IsNetworkAccessibleAsync(HttpContext, _context, user, id.Value))
            {
                return Forbid();
            }

            Network? network = await _context.Networks
                .Include(n => n.MikroTikServers)
                .Include(n => n.Sectors)
                .Include(n => n.Receivers)
                .Include(n => n.Clients)
                .Include(n => n.Profiles)
                .FirstOrDefaultAsync(n => n.Id == id);

            if (network == null)
            {
                return NotFound();
            }

            // إحصائيات الشبكة
            ViewBag.TotalServers = network.MikroTikServers?.Count ?? 0;
            ViewBag.ActiveServers = network.MikroTikServers?.Count(s => s.IsActive) ?? 0;
            ViewBag.TotalSectors = network.Sectors?.Count ?? 0;
            ViewBag.ActiveSectors = network.Sectors?.Count(s => s.IsActive) ?? 0;
            ViewBag.TotalReceivers = network.Receivers?.Count ?? 0;
            ViewBag.ActiveReceivers = network.Receivers?.Count(r => r.IsActive) ?? 0;
            ViewBag.TotalClients = network.Clients?.Count ?? 0;
            ViewBag.ActiveClients = network.Clients?.Count(c => c.IsActive) ?? 0;
            ViewBag.TotalProfiles = network.Profiles?.Count ?? 0;
            ViewBag.ActiveProfiles = network.Profiles?.Count(p => p.IsActive) ?? 0;

            int mainId = network.ParentNetworkId ?? network.Id;
            ViewBag.ManagerName = await GetManagerNameForNetworkAsync(mainId);
            ViewBag.IsSystemAdmin = User.IsInRole("SystemAdministrator");
            ViewBag.MainBalance = network.ParentNetworkId.HasValue
                ? (await _context.Networks.FindAsync(network.ParentNetworkId))?.Balance ?? 0m
                : network.Balance;
            return View(network);
        }

        /// <summary>
        /// تعديل حالة حساب مدير الشركة — مدير النظام فقط. عند التعديل تُحدَّث كل الشبكات التابعة لنفس الحالة.
        /// </summary>
        [Authorize(Roles = "SystemAdministrator")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditManagerStatus(int networkId, bool isActive)
        {
            Network? main = await _context.Networks
                .Include(n => n.ManagerUser)
                .Include(n => n.Users)
                .FirstOrDefaultAsync(n => n.Id == networkId && n.ParentNetworkId == null);
            if (main == null)
            {
                return NotFound();
            }

            ApplicationUser? manager = main.ManagerUserId != null ? main.ManagerUser : null;
            if (manager == null && main.Users != null)
            {
                HashSet<string> naIds = (await _userManager.GetUsersInRoleAsync("NetworkAdministrator")).Select(u => u.Id).ToHashSet();
                manager = main.Users.FirstOrDefault(u => naIds.Contains(u.Id));
            }
            if (manager == null)
            {
                TempData["Error"] = "لم يتم العثور على مدير شركة لهذه الشبكة.";
                return RedirectToAction(nameof(Index));
            }

            manager.IsActive = isActive;
            await _userManager.UpdateAsync(manager);

            NetworkStatus status = isActive ? NetworkStatus.Active : NetworkStatus.Inactive;
            int mainId = main.Id;
            List<Network> toUpdate = await _context.Networks
                .Where(n => n.Id == mainId || n.ParentNetworkId == mainId)
                .ToListAsync();
            foreach (Network? n in toUpdate)
            {
                n.Status = status;
            }
            await _context.SaveChangesAsync();

            TempData["Success"] = isActive
                ? "تم تفعيل حساب مدير الشركة وجميع الشبكات التابعة له."
                : "تم تعطيل حساب مدير الشركة وجميع الشبكات التابعة له.";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// إضافة رصيد لمدير الشركة (الشبكة) — مدير النظام فقط.
        /// </summary>
        [Authorize(Roles = "SystemAdministrator")]
        [HttpGet]
        public async Task<IActionResult> AddBalance(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            Network? main = await _context.Networks
                .Include(n => n.ManagerUser)
                .FirstOrDefaultAsync(n => n.Id == id && n.ParentNetworkId == null);
            if (main == null)
            {
                return NotFound();
            }

            ViewBag.Network = main;
            ViewBag.ManagerName = main.ManagerUser?.FullName ?? main.ManagerUser?.UserName ?? "-";
            return View();
        }

        [Authorize(Roles = "SystemAdministrator")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddBalance(int networkId, decimal amount)
        {
            if (amount <= 0)
            {
                TempData["Error"] = "المبلغ يجب أن يكون موجباً.";
                return RedirectToAction(nameof(AddBalance), new { id = networkId });
            }
            Network? main = await _context.Networks
                .FirstOrDefaultAsync(n => n.Id == networkId && n.ParentNetworkId == null);
            if (main == null)
            {
                return NotFound();
            }

            main.Balance += amount;
            await _context.SaveChangesAsync();
            TempData["Success"] = $"تم إضافة رصيد {amount:N2} بنجاح. الرصيد الحالي: {main.Balance:N2}.";
            return RedirectToAction(nameof(Index));
        }

        private async Task<string> GetManagerNameForNetworkAsync(int mainNetworkId)
        {
            Network? main = await _context.Networks
                .Include(n => n.ManagerUser)
                .Include(n => n.Users)
                .FirstOrDefaultAsync(n => n.Id == mainNetworkId && n.ParentNetworkId == null);
            if (main == null)
            {
                return "-";
            }

            if (main.ManagerUserId != null && main.ManagerUser != null)
            {
                return main.ManagerUser.FullName ?? main.ManagerUser.UserName ?? "-";
            }

            HashSet<string> naIds = (await _userManager.GetUsersInRoleAsync("NetworkAdministrator")).Select(u => u.Id).ToHashSet();
            ApplicationUser? mgr = main.Users?.FirstOrDefault(u => naIds.Contains(u.Id));
            return mgr != null ? (mgr.FullName ?? mgr.UserName ?? "-") : "-";
        }

        // GET: Network/SelectNetwork - إعادة توجيه عند الوصول بالرابط مباشرة (تفادي HTTP 405)
        [HttpGet]
        public IActionResult SelectNetwork()
        {
            if (User.IsInRole(RoleNames.NetworkAdministrator))
            {
                return RedirectToRoute("networkManager-dashboard");
            }

            if (User.IsInRole(RoleNames.SystemAdministrator))
            {
                return RedirectToRoute("systemAdmin-actions");
            }

            return RedirectToRoute("networkManager-dashboard");
        }

        // POST: Network/SelectNetwork
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SelectNetwork(int networkId)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            // التحقق من أن المستخدم لديه صلاحية على هذه الشبكة
            bool allowed = await NetworkHelper.IsNetworkAccessibleAsync(HttpContext, _context, user, networkId);
            if (allowed)
            {
                NetworkHelper.SetCurrentNetworkId(HttpContext, networkId);
                TempData["Success"] = AppMessages.OperationSuccess;
            }
            else
            {
                TempData["Error"] = "ليس لديك صلاحية على هذه الشبكة";
            }

            // إعادة التوجيه إلى لوحة التحكم المناسبة حسب دور المستخدم
            if (User.IsInRole(RoleNames.NetworkAdministrator))
            {
                return RedirectToRoute("networkManager-dashboard");
            }

            if (User.IsInRole(RoleNames.SystemAdministrator))
            {
                return RedirectToRoute("systemAdmin-actions");
            }

            return RedirectToRoute("networkManager-dashboard");
        }

        private bool NetworkExists(int id)
        {
            return _context.Networks.Any(e => e.Id == id);
        }

        private async Task<(FeaturePricing? Initial, FeaturePricing? Renewal)> GetNetworkPricingSettingsAsync()
        {
            List<FeaturePricing> pricingRows = await _context.FeaturePricings
                .AsNoTracking()
                .Where(p =>
                    p.IsActive &&
                    p.FeatureKey == NetworksFeatureKey &&
                    p.ChargeUnit == PricingChargeUnit.PerNetwork)
                .OrderByDescending(p => p.UpdatedAt)
                .ThenByDescending(p => p.Id)
                .ToListAsync();

            FeaturePricing? initial = pricingRows.FirstOrDefault(p => p.BillingPeriod == PricingBillingPeriod.OneTime);
            FeaturePricing? renewal = pricingRows.FirstOrDefault(p => p.BillingPeriod != PricingBillingPeriod.OneTime);
            return (initial, renewal);
        }

        private async Task EnsureNetworksSubscriptionAsync(
            int companyNetworkId,
            PricingBillingPeriod renewalBillingPeriod,
            DateTime now,
            CancellationToken ct)
        {
            NetworkServiceSubscription? sub = await _context.NetworkServiceSubscriptions
                .FirstOrDefaultAsync(s => s.NetworkId == companyNetworkId && s.FeatureKey == NetworksFeatureKey, ct);

            if (sub == null)
            {
                sub = new NetworkServiceSubscription
                {
                    NetworkId = companyNetworkId,
                    FeatureKey = NetworksFeatureKey,
                    BillingPeriod = renewalBillingPeriod,
                    StartAt = now,
                    ExpiresAt = BillingPeriodDateCalculator.AddPeriod(now, renewalBillingPeriod),
                    Status = NetworkServiceSubscriptionStatus.Active,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                _context.NetworkServiceSubscriptions.Add(sub);
                await _context.SaveChangesAsync(ct);
                await _usageSubscriptionChargeService.InitializeBaselineAsync(companyNetworkId, sub.Id, ct);
                return;
            }

            sub.BillingPeriod = renewalBillingPeriod;
            if (sub.ExpiresAt <= now)
            {
                sub.ExpiresAt = BillingPeriodDateCalculator.AddPeriod(now, renewalBillingPeriod);
            }
            sub.Status = NetworkServiceSubscriptionStatus.Active;
            sub.UpdatedAt = now;
            await _context.SaveChangesAsync(ct);
        }

        private async Task PopulateNetworkPricingPreviewAsync(ApplicationUser user)
        {
            (FeaturePricing? initialPricing, FeaturePricing? renewalPricing) = await GetNetworkPricingSettingsAsync();
            RecurringPricingPolicy recurringPolicy = RecurringPricingPolicyCodec.ReadFromPricings(initialPricing, renewalPricing);

            bool hasInitialPricing = initialPricing != null;
            bool hasRenewalPricing = renewalPricing != null;
            int freeInitialUnits = recurringPolicy.FreeInitialUnits;
            int freeRenewalUnits = recurringPolicy.FreeRenewalUnits;
            decimal initialPriceSyp = initialPricing != null ? WalletMath.CeilSyp(initialPricing.AmountSYP) : 0m;
            decimal renewalPriceSyp = renewalPricing != null ? WalletMath.CeilSyp(renewalPricing.AmountSYP) : 0m;
            string renewalPeriodLabel = renewalPricing != null
                ? PricingDisplay.BillingPeriodLabel(renewalPricing.BillingPeriod)
                : "غير محدد";

            bool hasMainNetwork = user.NetworkId.HasValue;
            string companyNetworkName = "شبكة جديدة";
            int totalCompanyNetworks = 0;
            bool shouldChargeNow = 0 >= freeInitialUnits;

            if (hasMainNetwork)
            {
                Network? selected = await _context.Networks
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == user.NetworkId!.Value);

                if (selected != null)
                {
                    CreatePricingPreviewResult preview = await _pricingPreviewService.BuildAsync(
                        selected.Id,
                        FeatureKeys.Networks,
                        PricingChargeUnit.PerNetwork,
                        PricingPreviewCounterKeys.Networks);
                    PricingPreviewViewBagMapper.Apply(ViewData, "NetworkPricing", preview);
                    companyNetworkName = preview.CompanyName;
                    totalCompanyNetworks = preview.TotalUnits;
                    shouldChargeNow = preview.ShouldChargeNow;
                }
            }

            ViewBag.NetworkPricingIsFirstFree = !hasMainNetwork;
            ViewBag.NetworkPricingCompanyName = companyNetworkName;
            ViewBag.NetworkPricingTotalNetworks = totalCompanyNetworks;
            ViewBag.NetworkPricingHasInitial = hasInitialPricing;
            ViewBag.NetworkPricingHasRenewal = hasRenewalPricing;
            ViewBag.NetworkPricingFreeInitialUnits = freeInitialUnits;
            ViewBag.NetworkPricingFreeRenewalUnits = freeRenewalUnits;
            ViewBag.NetworkPricingInitialSyp = initialPriceSyp;
            ViewBag.NetworkPricingRenewalSyp = renewalPriceSyp;
            ViewBag.NetworkPricingRenewalPeriodLabel = renewalPeriodLabel;
            ViewBag.NetworkPricingShouldChargeNow = shouldChargeNow;
            ViewBag.NetworkPricingIsConfigured = hasInitialPricing && hasRenewalPricing;
            ViewBag.NetworkPricingMissingInitial = !hasInitialPricing;
            ViewBag.NetworkPricingMissingRenewal = !hasRenewalPricing;
            ViewBag.IsCompanyOnboarding = !hasMainNetwork;
            ViewBag.CanAccessWalletTopUp = hasMainNetwork;
            ViewBag.SuggestTopUpAfterCreate = !hasMainNetwork
                && hasInitialPricing
                && hasRenewalPricing
                && initialPriceSyp > 0m;
            ViewBag.NetworkPricingDeferredOnCreate = !hasMainNetwork && shouldChargeNow && initialPriceSyp > 0m;
        }

        private static bool IsNetworkPricingConfigured(FeaturePricing? initial, FeaturePricing? renewal) =>
            initial != null &&
            initial.BillingPeriod == PricingBillingPeriod.OneTime &&
            renewal != null &&
            renewal.BillingPeriod != PricingBillingPeriod.OneTime;
    }
}
