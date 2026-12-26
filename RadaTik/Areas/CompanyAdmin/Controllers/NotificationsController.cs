using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services.Notifications;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
public partial class NotificationsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IUserNotificationInboxService _inbox;
    private readonly INotificationRequestDecisionService _requestDecision;

    public NotificationsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IUserNotificationInboxService inbox,
        INotificationRequestDecisionService requestDecision)
    {
        _context = context;
        _userManager = userManager;
        _inbox = inbox;
        _requestDecision = requestDecision;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        bool unreadOnly = true,
        string? sort = null,
        int? type = null,
        int page = 1,
        int? pageSize = null,
        string? q = null,
        string? when = null)
    {
        ViewData["Title"] = "التنبيهات";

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

        UserNotificationInboxPageData inboxPage = await _inbox.GetInboxPageAsync(new UserNotificationInboxQuery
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

        string normalizedSort = inboxPage.NormalizedSort;
        List<NotificationTypeChoice> typeChoices = inboxPage.TypeChoices.ToList();
        int filteredCount = inboxPage.FilteredCount;
        DateTime utcNow = DateTime.UtcNow;
        List<UserNotification> rows = inboxPage.Rows.ToList();
        IReadOnlyDictionary<int, NotificationAcceptRejectCapabilities> capabilities =
            await _requestDecision.ResolveManyAsync(rows, User);

        Dictionary<int, string> topUpClientNames = await ResolveClientTopUpNamesAsync(rows);
        Dictionary<int, SubscriptionBillingNoticePreview> billingPreviews =
            await ResolveSubscriptionBillingPreviewsAsync(rows);

        List<NotificationInboxItem> items = new(rows.Count);
        foreach (UserNotification n in rows)
        {
            string title = n.Title;
            string message = n.Message;
            string? highlightName = null;

            if (n.Type == NotificationType.ClientTopUpSubmitted)
            {
                int? clientId = NotificationInbox.TryParseEntityId(n.Key);
                if (clientId is int cid)
                {
                    topUpClientNames.TryGetValue(cid, out highlightName);
                }
            }
            else if (n.Type == NotificationType.SubscriptionExpiring)
            {
                int? subscriptionId = n.NetworkServiceSubscriptionId
                    ?? (n.Key?.StartsWith("SubBillDue3d:", StringComparison.OrdinalIgnoreCase) == true
                        ? NotificationInbox.TryParseEntityId(n.Key)
                        : null);
                if (subscriptionId is int sid && billingPreviews.TryGetValue(sid, out SubscriptionBillingNoticePreview? preview))
                {
                    title = $"تنبيه: قرب استحقاق «{preview.ServiceName}»";
                    message = preview.ShortMessage;
                    highlightName = preview.ServiceName;
                }
            }

            capabilities.TryGetValue(n.Id, out NotificationAcceptRejectCapabilities? caps);
            items.Add(new NotificationInboxItem
            {
                Id = n.Id,
                Title = title,
                Message = message,
                MessageHtml = NotificationInbox.HighlightMessageHtml(message, highlightName),
                IsRead = n.IsRead,
                TypeLabel = NotificationInbox.TypeLabel(n.Type),
                Icon = NotificationInbox.TypeIcon(n.Type),
                Tone = NotificationInbox.TypeTone(n.Type),
                WhenText = NotificationInbox.FormatWhen(n.CreatedAt, utcNow),
                WhenTitle = NotificationInbox.FormatExact(n.CreatedAt),
                DayGroup = NotificationInbox.DayGroupLabel(n.CreatedAt, utcNow),
                CanAcceptRequest = caps?.CanAccept == true,
                CanRejectRequest = caps?.CanReject == true,
                AcceptConfirmMessage = caps?.Confirm ?? "قبول هذا الطلب؟",
                RequiresRejectReason = n.Type == NotificationType.SpeedChangeRequestSubmitted
            });
        }

        NotificationInboxPage inboxModel = new()
        {
            Items = items,
            UnreadOnly = unreadOnly,
            Sort = normalizedSort,
            Query = inboxPage.NormalizedQuery,
            When = inboxPage.NormalizedWhen,
            Type = inboxPage.ActiveTypeValue,
            TypeLabel = inboxPage.ActiveTypeLabel,
            UnreadCount = typeChoices.Sum(c => c.Unread),
            TotalCount = typeChoices.Sum(c => c.Count),
            FilteredCount = filteredCount,
            Truncated = filteredCount > rows.Count,
            Page = inboxPage.Page,
            PageSize = inboxPage.PageSize,
            TotalPages = inboxPage.TotalPages,
            RangeStart = NotificationInbox.RangeStart(inboxPage.Page, inboxPage.PageSize, rows.Count),
            RangeEnd = NotificationInbox.RangeEnd(inboxPage.Page, inboxPage.PageSize, rows.Count),
            Types = typeChoices
        };

        return View(inboxModel);
    }

    private async Task<Dictionary<int, string>> ResolveClientTopUpNamesAsync(IReadOnlyList<UserNotification> rows)
    {
        List<int> clientIds = rows
            .Where(n => n.Type == NotificationType.ClientTopUpSubmitted)
            .Select(n => NotificationInbox.TryParseEntityId(n.Key))
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        if (clientIds.Count == 0)
        {
            return new Dictionary<int, string>();
        }

        return await _context.Clients
            .AsNoTracking()
            .Where(c => clientIds.Contains(c.Id) && c.Name != null && c.Name != "")
            .ToDictionaryAsync(c => c.Id, c => c.Name!);
    }

    private async Task<Dictionary<int, SubscriptionBillingNoticePreview>> ResolveSubscriptionBillingPreviewsAsync(
        IReadOnlyList<UserNotification> rows)
    {
        List<int> subscriptionIds = rows
            .Where(n => n.Type == NotificationType.SubscriptionExpiring)
            .Select(n => n.NetworkServiceSubscriptionId
                ?? (n.Key?.StartsWith("SubBillDue3d:", StringComparison.OrdinalIgnoreCase) == true
                    ? NotificationInbox.TryParseEntityId(n.Key)
                    : null))
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        Dictionary<int, SubscriptionBillingNoticePreview> result = new();
        foreach (int subscriptionId in subscriptionIds)
        {
            SubscriptionBillingNoticePreview? preview =
                await SubscriptionBillingNoticeHelper.BuildPreviewAsync(_context, subscriptionId);
            if (preview != null)
            {
                result[subscriptionId] = preview;
            }
        }

        return result;
    }

    [HttpGet]
    public async Task<IActionResult> UnreadCount()
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Json(new { count = 0 });
        }

        int count = await _inbox.GetUnreadCountAsync(user.Id);
        return Json(new { count });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(int id, string? returnUrl = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        UserNotificationMutationResult markResult = await _inbox.MarkReadAsync(user.Id, id);
        if (markResult.NotFound)
        {
            return NotFound();
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkReadSelected(
        int[]? ids,
        bool unreadOnly = true,
        string? sort = null,
        int? type = null,
        int page = 1,
        int pageSize = NotificationInbox.DefaultPageSize,
        string? q = null,
        string? when = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        int[] selected = (ids ?? [])
            .Where(id => id > 0)
            .Distinct()
            .Take(NotificationInbox.MaxBulkSelection)
            .ToArray();

        if (selected.Length == 0)
        {
            TempData["Info"] = "حدد تنبيهاً واحداً على الأقل.";
            return RedirectToInbox(unreadOnly, sort, type, page, pageSize, q, when);
        }

        UserNotificationMutationResult selectedResult = await _inbox.MarkReadManyAsync(user.Id, selected);
        if (selectedResult.AffectedCount > 0)
        {
            TempData["Success"] = $"تم تعليم {selectedResult.AffectedCount} تنبيهاً كمقروء.";
        }
        else
        {
            TempData["Info"] = "التنبيهات المحددة مقروءة مسبقاً.";
        }

        return RedirectToInbox(unreadOnly, sort, type, page, pageSize, q, when);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead(
        bool unreadOnly = true,
        string? sort = null,
        int? type = null,
        int page = 1,
        int pageSize = NotificationInbox.DefaultPageSize,
        string? q = null,
        string? when = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        UserNotificationMutationResult allResult = await _inbox.MarkAllReadAsync(user.Id, type);
        if (allResult.AffectedCount == 0)
        {
            TempData["Info"] = "لا توجد تنبيهات غير مقروءة.";
        }
        else if (allResult.TypeLabel == null)
        {
            TempData["Success"] = $"تم تعليم {allResult.AffectedCount} تنبيهاً كمقروء.";
        }
        else
        {
            TempData["Success"] = $"تم تعليم تنبيهات «{allResult.TypeLabel}» كمقروءة ({allResult.AffectedCount}).";
        }

        return RedirectToInbox(unreadOnly, sort, type, page, pageSize, q, when);
    }

    [HttpGet]
    public IActionResult Open(int id) => RedirectToAction(nameof(Details), new { id });

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, string? returnUrl = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        UserNotificationMutationResult deleteResult = await _inbox.DeleteAsync(user.Id, id);
        if (deleteResult.NotFound)
        {
            return NotFound();
        }

        TempData["Success"] = "تم حذف التنبيه.";

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSelected(
        int[]? ids,
        bool unreadOnly = true,
        string? sort = null,
        int? type = null,
        int page = 1,
        int pageSize = NotificationInbox.DefaultPageSize,
        string? q = null,
        string? when = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        int[] selected = (ids ?? [])
            .Where(id => id > 0)
            .Distinct()
            .Take(NotificationInbox.MaxBulkSelection)
            .ToArray();

        if (selected.Length == 0)
        {
            TempData["Info"] = "حدد تنبيهاً واحداً على الأقل للحذف.";
            return RedirectToInbox(unreadOnly, sort, type, page, pageSize, q, when);
        }

        UserNotificationMutationResult deleteMany = await _inbox.DeleteManyAsync(user.Id, selected);
        if (deleteMany.AffectedCount == 0)
        {
            TempData["Info"] = "لم يتم العثور على التنبيهات المحددة.";
            return RedirectToInbox(unreadOnly, sort, type, page, pageSize, q, when);
        }

        TempData["Success"] = $"تم حذف {deleteMany.AffectedCount} تنبيهاً.";
        return RedirectToInbox(unreadOnly, sort, type, page, pageSize, q, when);
    }

    private IActionResult RedirectToInbox(
        bool unreadOnly,
        string? sort,
        int? type,
        int page = 1,
        int pageSize = NotificationInbox.DefaultPageSize,
        string? q = null,
        string? when = null)
    {
        string normalized = NotificationInbox.NormalizeSort(sort);
        string? normalizedQuery = NotificationInbox.NormalizeQuery(q);
        string normalizedWhen = NotificationInbox.NormalizeWhen(when);
        int normalizedPageSize = NotificationInbox.NormalizePageSize(pageSize);
        int normalizedPage = page < 1 ? 1 : page;
        if (NotificationInbox.TryGetTypeFilter(type, out NotificationType? singleType, out bool isSmartPayGroup))
        {
            int typeValue = isSmartPayGroup
                ? NotificationInbox.SmartPayGroupFilter
                : (int)singleType!.Value;
            return RedirectToAction(nameof(Index), new
            {
                unreadOnly,
                sort = normalized,
                type = typeValue,
                page = normalizedPage,
                pageSize = normalizedPageSize,
                q = normalizedQuery,
                when = normalizedWhen
            });
        }

        return RedirectToAction(nameof(Index), new
        {
            unreadOnly,
            sort = normalized,
            page = normalizedPage,
            pageSize = normalizedPageSize,
            q = normalizedQuery,
            when = normalizedWhen
        });
    }

}
