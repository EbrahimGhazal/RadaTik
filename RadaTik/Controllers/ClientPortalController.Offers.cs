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
        /// <summary>عروض الأسعار النشطة الظاهرة للمشترك.</summary>
        [HttpGet]
        public async Task<IActionResult> Offers(CancellationToken ct = default)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك.";
                return RedirectToRoute("clientPortal-actions", new { action = "MyProfile" });
            }

            IClientPriceOfferPortalService offerPortal =
                HttpContext.RequestServices.GetRequiredService<IClientPriceOfferPortalService>();
            ClientPriceOfferPortalPage page = await offerPortal.GetVisibleOffersAsync(client, ct);
            ViewData["Title"] = "عروض الأسعار";
            return View(page);
        }

        [HttpGet]
        public async Task<IActionResult> OfferDetails(int id, CancellationToken ct = default)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك.";
                return RedirectToRoute("clientPortal-actions", new { action = "MyProfile" });
            }

            IClientPriceOfferJoinService joinService =
                HttpContext.RequestServices.GetRequiredService<IClientPriceOfferJoinService>();
            ClientPriceOfferDetailPage? page = await joinService.GetDetailAsync(client, id, ct);
            if (page == null)
            {
                TempData["Error"] = "العرض غير متاح لحسابك حالياً.";
                return RedirectToRoute("clientPortal-actions", new { action = "Offers" });
            }

            ViewData["Title"] = page.Card.Title;
            return View(page);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AcknowledgeOffer(int offerId, bool confirmed, string? returnAction, CancellationToken ct = default)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك.";
                return RedirectToRoute("clientPortal-actions", new { action = "MyProfile" });
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            IClientPriceOfferPortalService offerPortal =
                HttpContext.RequestServices.GetRequiredService<IClientPriceOfferPortalService>();
            (bool ok, string message) = await offerPortal.AcknowledgeAsync(
                client.Id,
                offerId,
                user?.Id,
                confirmed,
                ct);

            TempData[ok ? "Success" : "Error"] = message;
            if (ok)
            {
                return RedirectToRoute("clientPortal-actions", new { action = "OfferDetails", id = offerId });
            }

            string action = string.IsNullOrWhiteSpace(returnAction) ? "Offers" : returnAction.Trim();
            if (!string.Equals(action, "Index", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(action, "Offers", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(action, "OfferDetails", StringComparison.OrdinalIgnoreCase))
            {
                action = "Offers";
            }

            return RedirectToRoute("clientPortal-actions", new { action, id = offerId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> JoinOffer(int offerId, CancellationToken ct = default)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك.";
                return RedirectToRoute("clientPortal-actions", new { action = "MyProfile" });
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account", new { area = "" });
            }

            IClientPriceOfferJoinService joinService =
                HttpContext.RequestServices.GetRequiredService<IClientPriceOfferJoinService>();
            ClientPriceOfferJoinResult result = await joinService.JoinAsync(client.Id, offerId, user.Id, ct);

            TempData[result.Ok ? "Success" : "Error"] = result.Message;
            if (result.RedirectToMaintenance)
            {
                return RedirectToRoute("clientPortal-actions", new { action = "MaintenanceInvoices" });
            }

            if (result.RedirectToTopUp)
            {
                return RedirectToRoute("clientPortal-actions", new { action = "RequestTopUp" });
            }

            return RedirectToRoute("clientPortal-actions", new { action = "OfferDetails", id = offerId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelOfferJoin(int offerId, CancellationToken ct = default)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك.";
                return RedirectToRoute("clientPortal-actions", new { action = "MyProfile" });
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account", new { area = "" });
            }

            IClientPriceOfferJoinService joinService =
                HttpContext.RequestServices.GetRequiredService<IClientPriceOfferJoinService>();
            ClientPriceOfferJoinResult result = await joinService.CancelScheduledJoinAsync(
                client.Id,
                offerId,
                user.Id,
                ct);

            TempData[result.Ok ? "Success" : "Error"] = result.Message;
            return RedirectToRoute("clientPortal-actions", new { action = "OfferDetails", id = offerId });
        }

    }
}