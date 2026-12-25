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
        // GET: Clients
        public async Task<IActionResult> Index()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            IReadOnlyList<string> userRoles = (await _userManager.GetRolesAsync(user)).ToList();
            int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            ClientIndexListQuery listQuery = ClientIndexListQuery.FromRequest(Request);
            ClientIndexPageModel page = await _app.ListQuery.BuildIndexPageAsync(
                user,
                User,
                userRoles,
                selectedNetworkId,
                listQuery);

            return page.Access switch
            {
                ClientListAccessOutcome.Forbidden => Forbid(),
                ClientListAccessOutcome.RequiresNetworkSelection => RedirectToNetworkIndexWithError(),
                _ => await BindIndexViewAsync(page)
            };
        }

        /// <summary>
        /// صفحة صفوف HTML مطابقة للبحث/الفلتر/الترتيب الحالي.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> IndexRowsPartial()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Unauthorized();
            }

            IReadOnlyList<string> userRoles = (await _userManager.GetRolesAsync(user)).ToList();
            int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            ClientIndexListQuery listQuery = ClientIndexListQuery.FromRequest(Request, honorExplicitSkipTake: true);

            ClientIndexPageModel page = await _app.ListQuery.BuildIndexRowsWindowAsync(
                user,
                User,
                userRoles,
                selectedNetworkId,
                listQuery);

            if (page.Access != ClientListAccessOutcome.Ok)
            {
                return page.Access == ClientListAccessOutcome.Forbidden
                    ? Forbid()
                    : BadRequest();
            }

            BindIndexViewBag(page);
            Response.Headers["X-Clients-Total"] = page.TotalCount.ToString();
            Response.Headers["X-Clients-Matched"] = page.MatchedCount.ToString();
            Response.Headers["X-Clients-Skip"] = page.Skip.ToString();
            Response.Headers["X-Clients-Count"] = page.Clients.Count.ToString();
            Response.Headers["X-Clients-Page"] = page.Page.ToString();
            Response.Headers["X-Clients-Page-Size"] = page.PageSize.ToString();
            Response.Headers["X-Clients-Has-More"] = page.HasMore ? "1" : "0";
            ViewData["ClientsWindowMeta"] = true;
            ViewData["ClientsWindowTotal"] = page.TotalCount;
            ViewData["ClientsWindowMatched"] = page.MatchedCount;
            ViewData["ClientsWindowHasMore"] = page.HasMore ? "1" : "0";
            ViewData["ClientsWindowCount"] = page.Clients.Count;
            ViewData["ClientsWindowSkip"] = page.Skip;
            ViewData["ClientsWindowPage"] = page.Page;
            ViewData["ClientsWindowPageSize"] = page.PageSize;
            return PartialView("~/Areas/CompanyAdmin/Views/Clients/_ClientsIndexTableRows.cshtml", page.Clients);
        }

        /// <summary>معرّفات كل المشتركين المطابقين للبحث والفلتر الحالي (تحديد الكل عبر الصفحات).</summary>
        [HttpGet]
        public async Task<IActionResult> IndexMatchingIdsJson()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Unauthorized();
            }

            IReadOnlyList<string> userRoles = (await _userManager.GetRolesAsync(user)).ToList();
            int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            ClientIndexListQuery listQuery = ClientIndexListQuery.FromRequest(Request);
            IReadOnlyList<ClientIndexMatchItem> items = await _app.ListQuery.GetMatchingClientsAsync(
                user,
                User,
                userRoles,
                selectedNetworkId,
                listQuery);

            return Json(new
            {
                success = true,
                count = items.Count,
                items = items.Select(i => new
                {
                    id = i.Id,
                    name = i.Name,
                    profilePrice = i.ProfilePrice,
                    serverId = i.ServerId,
                    servingServerId = i.ServingServerId,
                    serverName = i.ServerName,
                    connected = i.Connected
                })
            });
        }

        /// <summary>
        /// سيرفرات حضور مشترك واحد (للوحة/نسخ) — لا تُضمَّن في HTML أول رسم.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> PresenceServersJson(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new { success = false });
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Unauthorized();
            }

            IReadOnlyList<ClientPresenceServerItem> servers =
                await _app.ListQuery.GetPresenceServersAsync(id);
            return Json(new
            {
                success = true,
                servers = servers.Select(s => new { id = s.Id, name = s.Name })
            });
        }

        /// <summary>
        /// حالة الاتصال الحية (لا تُستدعى أثناء Render الصفحة حتى لا تبطئها).
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> ConnectionStatusJson(bool forceRefresh = false)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Unauthorized();
            }

            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (!networkId.HasValue)
            {
                return BadRequest(new { success = false, message = "يرجى تحديد شبكة أولاً" });
            }

            try
            {
                ClientLiveConnectionStatus status = await _app.ListQuery.GetLiveConnectionStatusAsync(
                    networkId.Value,
                    forceRefresh);
                return Json(new
                {
                    success = true,
                    ready = status.Ready,
                    connectedIds = status.ConnectedClientIds.ToArray(),
                    connectedByClient = status.ConnectedClientServers.ToDictionary(
                        kv => kv.Key.ToString(),
                        kv => kv.Value),
                    connectedCount = status.ConnectedClientIds.Count,
                    capturedAt = status.CapturedAt
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "فشل جلب حالة الاتصال للشبكة {NetworkId}", networkId);
                return StatusCode(500, new { success = false, message = "تعذر جلب حالة الاتصال" });
            }
        }

        private IActionResult RedirectToNetworkIndexWithError()
        {
            TempData["Error"] = "يرجى تحديد شبكة أولاً";
            return RedirectToAction("Index", "Network");
        }

        /// <summary>مسار عرض قائمة المشتركين — يُخصَّص لمسار الموظف ليعيد استخدام نفس قالب المدير.</summary>
        protected virtual string ClientsIndexViewName =>
            "~/Areas/CompanyAdmin/Views/Clients/Index.cshtml";

        protected virtual Task<IActionResult> BindIndexViewAsync(ClientIndexPageModel page)
        {
            BindIndexViewBag(page);
            return Task.FromResult<IActionResult>(View(ClientsIndexViewName, page.Clients));
        }

        private void BindIndexViewBag(ClientIndexPageModel page)
        {
            ViewBag.DbAccountMap = page.DbAccountMap;
            ViewBag.PendingClientIds = page.PendingClientIds;
            ViewBag.ConnectedClientIds = page.ConnectedClientIds;
            ViewBag.ConnectionsReady = page.ConnectionsReady;
            ViewBag.Networks = page.AvailableNetworks;
            ViewBag.CurrentNetworkId = page.CurrentNetworkId;
            ViewBag.CopyTargetServers = page.CopyTargetServers;
            ViewBag.MultiPresenceClientIds = page.MultiPresenceClientIds;
            ViewBag.OverdueInstallationClientIds = page.OverdueInstallationClientIds;
            ViewBag.ClientIndexStats = page.Stats;
            ViewBag.ClientIndexTotalCount = page.TotalCount;
            ViewBag.ClientIndexMatchedCount = page.MatchedCount;
            ViewBag.ClientIndexSkip = page.Skip;
            ViewBag.ClientIndexTake = page.Take;
            ViewBag.ClientIndexPage = page.Page;
            ViewBag.ClientIndexPageSize = page.PageSize;
            ViewBag.ClientIndexHasMore = page.HasMore;
            ViewBag.ClientPagePermissions = page.PagePermissions;
        }
    }
}
