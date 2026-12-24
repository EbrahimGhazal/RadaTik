using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.PricingPolicies;
using RadaTik.Services.PricingPreview;
using RadaTik.Helpers;
using RadaTik.Security;
using System.Threading.Tasks;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Storage;

namespace RadaTik.Controllers
{
    public partial class ClientsController : Controller
    {
        // GET: Clients/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            IReadOnlyList<string> userRoles = (await _userManager.GetRolesAsync(user)).ToList();
            bool canLoadMikroTik = User.IsInRole(RoleNames.NetworkAdministrator);

            ClientDetailsPageModel page;
            try
            {
                page = await _app.ListQuery.BuildDetailsPageAsync(
                    id.Value,
                    user,
                    User,
                    userRoles,
                    canLoadMikroTik);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "فشل تحميل صفحة تفاصيل العميل {ClientId}", id);
                page = await BuildDetailsFallbackAsync(id.Value, user, User, userRoles);
            }

            return page.Access switch
            {
                ClientListAccessOutcome.Forbidden => Forbid(),
                ClientListAccessOutcome.NotFound => NotFound(),
                _ => BindDetailsView(page)
            };
        }

        private async Task<ClientDetailsPageModel> BuildDetailsFallbackAsync(
            int clientId,
            ApplicationUser user,
            System.Security.Claims.ClaimsPrincipal principal,
            IReadOnlyList<string> userRoles)
        {
            bool isEmployee = userRoles.Contains(RoleNames.CompanyEmployee) ||
                              userRoles.Contains(RoleNames.EmployeeLegacy);
            bool isClientOnly = userRoles.Contains(RoleNames.Client) && !isEmployee &&
                                !userRoles.Contains(RoleNames.NetworkAdministrator);

            if (isClientOnly && (user.ClientId == null || user.ClientId != clientId))
            {
                return new ClientDetailsPageModel { Access = ClientListAccessOutcome.Forbidden };
            }

            if (!isClientOnly && !await _app.Permission.HasPermissionAsync(principal, "Clients.View"))
            {
                return new ClientDetailsPageModel { Access = ClientListAccessOutcome.Forbidden };
            }

            Client? client = await _context.Clients
                .Include(c => c.Receiver)
                .Include(c => c.MikroTikServer)
                .Include(c => c.ActiveServingServer)
                .Include(c => c.ServerPresences)
                    .ThenInclude(p => p.MikroTikServer)
                .Include(c => c.Profile)
                .FirstOrDefaultAsync(m => m.Id == clientId);

            if (client == null)
            {
                return new ClientDetailsPageModel { Access = ClientListAccessOutcome.NotFound };
            }

            return new ClientDetailsPageModel
            {
                Access = ClientListAccessOutcome.Ok,
                Client = client,
                IsClientOnly = isClientOnly,
                CanEditClient = !isClientOnly,
                MikroTikError = "تعذر تحميل بعض البيانات الإضافية. يتم عرض بيانات المشترك المحفوظة."
            };
        }

        private IActionResult BindDetailsView(ClientDetailsPageModel page)
        {
            ViewBag.IsPendingClientApproval = page.IsPendingClientApproval;
            ViewBag.RenewalBlockedMessage = page.RenewalBlockedMessage;
            ViewBag.MikroTikInfo = page.MikroTikInfo;
            ViewBag.MikroTikError = page.MikroTikError;
            ViewBag.IsClientView = page.IsClientView;
            ViewBag.IsClientOnly = page.IsClientOnly;
            ViewBag.CanEditClient = page.CanEditClient;
            ViewBag.RecentTopUps = page.RecentTopUps;
            return View(page.Client);
        }

        /// <summary>حفظ موعد التركيب المجدول (أو مسحه للرجوع لتاريخ الإضافة كاحتياطي).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "NetworkAdministrator,CompanyEmployee,Employee")]
        [RequirePermission("Clients.Edit")]
        public async Task<IActionResult> SetScheduledInstallationDate(int id, DateTime? scheduledInstallationDate)
        {
            var currentUser = await _userManager.GetUserAsync(User);
            var networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);
            if (!networkId.HasValue)
            {
                TempData["Error"] = "يرجى تحديد شبكة أولاً";
                return RedirectToAction("Index", "Network");
            }

            var client = await _context.Clients
                .FirstOrDefaultAsync(c => c.Id == id && c.NetworkId == networkId.Value);
            if (client == null)
            {
                return NotFound();
            }

            client.ScheduledInstallationDate = scheduledInstallationDate;
            await _context.SaveChangesAsync();

            if (scheduledInstallationDate.HasValue)
            {
                TempData["Success"] = $"تم تحديث موعد التركيب إلى {scheduledInstallationDate.Value:yyyy/MM/dd HH:mm}.";
            }
            else
            {
                TempData["Success"] = "تم مسح موعد التركيب المجدول؛ سيُستخدم تاريخ إضافة العميل كاحتياطي في لوحة المهام.";
            }

            return RedirectToAction(nameof(Details), new { id });
        }

        /// <summary>تغذية رصيد العميل - من مدير النظام أو مدير الشبكة</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = $"{RoleNames.SystemAdministrator},{RoleNames.NetworkAdministrator}")]
        public async Task<IActionResult> TopUpBalance(int id, decimal amount, string? notes)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            bool isSystemAdmin = User.IsInRole(RoleNames.SystemAdministrator);
            bool isNetworkManager = User.IsInRole(RoleNames.NetworkAdministrator);
            if (!isSystemAdmin && !isNetworkManager)
            {
                TempData["Error"] = "غير مصرح بتغذية الرصيد.";
                return RedirectToAction(nameof(Details), new { id });
            }

            ClientTopUpSource sourceType = isSystemAdmin
                ? ClientTopUpSource.SystemAdmin
                : ClientTopUpSource.NetworkManager;
            int? actorNetworkId = isNetworkManager
                ? NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user)
                : null;

            try
            {
                ClientWalletTopUpOutcome outcome = await _app.WalletTopUp.TopUpAsync(new ClientWalletTopUpCommand
                {
                    ClientId = id,
                    Amount = amount,
                    ActorUserId = user.Id,
                    SourceType = sourceType,
                    ActorNetworkId = actorNetworkId,
                    Notes = notes,
                    ActorDisplayName = user.FullName ?? user.UserName
                });
                return ApplyWalletTopUpOutcome(outcome, id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ في تغذية رصيد العميل {ClientId}", id);
                TempData["Error"] = "حدث خطأ أثناء تغذية الرصيد.";
                return RedirectToAction(nameof(Details), new { id });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = $"{RoleNames.SystemAdministrator},{RoleNames.NetworkAdministrator}")]
        public async Task<IActionResult> GiftVipBalance(int id, decimal amount, string? notes)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            Client? client = await _context.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
            if (client == null)
            {
                return NotFound();
            }

            if (!client.IsVip)
            {
                TempData["Error"] = "الهدية المالية متاحة للمشتركين المميزين فقط. فعّل VIP أولاً.";
                return RedirectToAction(nameof(Details), new { id });
            }

            bool isSystemAdmin = User.IsInRole(RoleNames.SystemAdministrator);
            ClientTopUpSource sourceType = isSystemAdmin
                ? ClientTopUpSource.SystemAdmin
                : ClientTopUpSource.NetworkManager;
            int? actorNetworkId = isSystemAdmin
                ? null
                : NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            string giftNotes = string.IsNullOrWhiteSpace(notes)
                ? "هدية VIP"
                : $"هدية VIP: {notes.Trim()}";

            try
            {
                ClientWalletTopUpOutcome outcome = await _app.WalletTopUp.TopUpAsync(new ClientWalletTopUpCommand
                {
                    ClientId = id,
                    Amount = amount,
                    ActorUserId = user.Id,
                    SourceType = sourceType,
                    ActorNetworkId = actorNetworkId,
                    Notes = giftNotes,
                    ActorDisplayName = user.FullName ?? user.UserName
                });
                return ApplyWalletTopUpOutcome(outcome, id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ في هدية VIP للعميل {ClientId}", id);
                TempData["Error"] = "حدث خطأ أثناء منح هدية VIP.";
                return RedirectToAction(nameof(Details), new { id });
            }
        }

        /// <summary>تجديد الاشتراك ذاتياً من قبل المشترك: حسم سعر الباقة من رصيد محفظته وتمديد شهر</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = RoleNames.Client)]
        public async Task<IActionResult> SelfRenewSubscription(int id)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null || user.ClientId != id)
            {
                TempData["Error"] = "غير مصرح بتجديد هذا الحساب.";
                return RedirectToAction("Index", "Home");
            }

            try
            {
                ClientOperationOutcome outcome = await _app.SelfRenewal.RenewFromWalletAsync(id, user.Id);
                return ApplyClientOperationOutcome(outcome, nameof(Details), new { id });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ في التجديد الذاتي للعميل {ClientId}", id);
                TempData["Error"] = "حدث خطأ أثناء التجديد. يرجى المحاولة لاحقاً أو التواصل مع الإدارة.";
                return RedirectToAction(nameof(Details), new { id });
            }
        }
    }
}
