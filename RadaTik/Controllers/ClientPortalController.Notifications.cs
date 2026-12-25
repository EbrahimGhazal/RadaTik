using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Domain.FaultDiagnosis;
using RadaTik.Domain.Common;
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
    public partial class ClientPortalController
    {
        [HttpGet]
        public async Task<IActionResult> UnreadNotificationsCount()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Json(new { count = 0 });
            }

            int count = await _portalNotifications.GetUnreadCountAsync(user.Id);

            int offersUnconfirmed = 0;
            try
            {
                Client? client = await GetCurrentClientAsync();
                if (client != null)
                {
                    IClientPriceOfferPortalService offerPortal =
                        HttpContext.RequestServices.GetRequiredService<IClientPriceOfferPortalService>();
                    ClientPriceOfferPortalPage offers = await offerPortal.GetVisibleOffersAsync(client);
                    offersUnconfirmed = offers.UnconfirmedCount;
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Unread offer badge skipped");
            }

            return Json(new { count, offersUnconfirmed });
        }

        [HttpGet]
        public async Task<IActionResult> Notifications(bool unreadOnly = false)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account", new { area = "" });
            }

            IReadOnlyList<UserNotification> items =
                await _portalNotifications.ListAsync(user.Id, unreadOnly);

            ViewBag.UnreadOnly = unreadOnly;
            return View(items);
        }

        [HttpGet]
        public async Task<IActionResult> OpenNotification(int id)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account", new { area = "" });
            }

            ServiceResult<ClientPortalNotificationOpenResult> open =
                await _portalNotifications.OpenAsync(user.Id, id);
            if (!open.IsSuccess || open.Value == null)
            {
                TempData["Error"] = open.ErrorMessage ?? "لم يتم العثور على الإشعار المطلوب.";
                return RedirectToAction(nameof(Notifications));
            }

            string? targetUrl = BuildClientNotificationTargetUrl(open.Value.Target);
            if (!string.IsNullOrWhiteSpace(targetUrl) && Url.IsLocalUrl(targetUrl))
            {
                return Redirect(targetUrl);
            }

            return RedirectToAction(nameof(Notifications));
        }

        private string? BuildClientNotificationTargetUrl(ClientPortalNotificationTarget target)
        {
            if (target.Id.HasValue)
            {
                return Url.RouteUrl("clientPortal-actions", new { action = target.Action, id = target.Id.Value });
            }

            return Url.RouteUrl("clientPortal-actions", new { action = target.Action });
        }
    }
}