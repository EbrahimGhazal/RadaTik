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
using RadaTik.Services.Notifications;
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
        public async Task<IActionResult> Notifications(
            bool unreadOnly = false,
            string? sort = null,
            int? type = null,
            int page = 1,
            int? pageSize = null,
            string? q = null,
            string? when = null)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account", new { area = "" });
            }

            (int savedPageSize, string savedSort) = NotificationInbox.ReadPrefs(
                Request.Cookies[NotificationInbox.PrefsCookieName]);
            int resolvedPageSize = Request.Query.ContainsKey("pageSize")
                ? NotificationInbox.NormalizePageSize(pageSize)
                : savedPageSize;
            string resolvedSort = Request.Query.ContainsKey("sort")
                ? NotificationInbox.NormalizeSort(sort)
                : savedSort;
            Response.Cookies.Append(
                NotificationInbox.PrefsCookieName,
                NotificationInbox.WritePrefs(resolvedPageSize, resolvedSort),
                new CookieOptions
                {
                    IsEssential = true,
                    HttpOnly = true,
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Lax,
                    Expires = DateTimeOffset.UtcNow.AddDays(180)
                });

            UserNotificationInboxPageData inboxPage = await _portalNotifications.ListPageAsync(
                user.Id,
                new UserNotificationInboxQuery
                {
                    UserId = user.Id,
                    UnreadOnly = unreadOnly,
                    Sort = resolvedSort,
                    Type = type,
                    Page = page,
                    PageSize = resolvedPageSize,
                    Query = q,
                    When = when
                });

            DateTime utcNow = DateTime.UtcNow;
            List<NotificationInboxItem> items = inboxPage.Rows.Select(n => new NotificationInboxItem
            {
                Id = n.Id,
                Title = n.Title,
                Message = n.Message,
                IsRead = n.IsRead,
                TypeLabel = NotificationInbox.TypeLabel(n.Type),
                Icon = NotificationInbox.TypeIcon(n.Type),
                Tone = NotificationInbox.TypeTone(n.Type),
                WhenText = NotificationInbox.FormatWhen(n.CreatedAt, utcNow),
                WhenTitle = NotificationInbox.FormatExact(n.CreatedAt),
                DayGroup = NotificationInbox.DayGroupLabel(n.CreatedAt, utcNow)
            }).ToList();

            List<NotificationTypeChoice> typeChoices = inboxPage.TypeChoices.ToList();
            return View(new NotificationInboxPage
            {
                Items = items,
                UnreadOnly = unreadOnly,
                Sort = inboxPage.NormalizedSort,
                Query = inboxPage.NormalizedQuery,
                When = inboxPage.NormalizedWhen,
                Type = inboxPage.ActiveTypeValue,
                TypeLabel = inboxPage.ActiveTypeLabel,
                UnreadCount = typeChoices.Sum(c => c.Unread),
                TotalCount = typeChoices.Sum(c => c.Count),
                FilteredCount = inboxPage.FilteredCount,
                Truncated = inboxPage.FilteredCount > items.Count,
                Page = inboxPage.Page,
                PageSize = inboxPage.PageSize,
                TotalPages = inboxPage.TotalPages,
                RangeStart = NotificationInbox.RangeStart(inboxPage.Page, inboxPage.PageSize, items.Count),
                RangeEnd = NotificationInbox.RangeEnd(inboxPage.Page, inboxPage.PageSize, items.Count),
                Types = typeChoices
            });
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