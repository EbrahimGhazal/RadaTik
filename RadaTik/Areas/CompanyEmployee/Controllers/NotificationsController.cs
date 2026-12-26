using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Models.Business;
using global::RadaTik.Security;
using global::RadaTik.Services.Notifications;

namespace RadaTik.Areas.CompanyEmployee.Controllers;

[Area("CompanyEmployee")]
[Authorize(Roles = $"{RoleNames.CompanyEmployee},{RoleNames.EmployeeLegacy}")]
public class NotificationsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IUserNotificationInboxService _inbox;

    public NotificationsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IUserNotificationInboxService inbox)
    {
        _context = context;
        _userManager = userManager;
        _inbox = inbox;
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
        ViewData["InboxRoute"] = "employee-notifications";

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

        List<UserNotification> rows = inboxPage.Rows.ToList();
        Dictionary<int, CompanyEmployeeTaskStatus> taskStatuses = await LoadRelatedTaskStatusesAsync(rows);
        DateTime utcNow = DateTime.UtcNow;
        List<NotificationInboxItem> items = new(rows.Count);
        foreach (UserNotification n in rows)
        {
            int? taskId = EmployeeNotificationReadRules.TryParseErpTaskId(n.Key);
            CompanyEmployeeTaskStatus? status = taskId is int id && taskStatuses.TryGetValue(id, out CompanyEmployeeTaskStatus s)
                ? s
                : null;
            items.Add(new NotificationInboxItem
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
                DayGroup = NotificationInbox.DayGroupLabel(n.CreatedAt, utcNow),
                CanMarkRead = EmployeeNotificationReadRules.CanMarkAsRead(n, status)
            });
        }

        List<NotificationTypeChoice> typeChoices = inboxPage.TypeChoices.ToList();
        NotificationInboxPage inboxModel = new()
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
            Truncated = inboxPage.FilteredCount > rows.Count,
            Page = inboxPage.Page,
            PageSize = inboxPage.PageSize,
            TotalPages = inboxPage.TotalPages,
            RangeStart = NotificationInbox.RangeStart(inboxPage.Page, inboxPage.PageSize, rows.Count),
            RangeEnd = NotificationInbox.RangeEnd(inboxPage.Page, inboxPage.PageSize, rows.Count),
            Types = typeChoices
        };

        return View(inboxModel);
    }

    [HttpGet]
    public async Task<IActionResult> UnreadCount()
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Json(new { count = 0 });
        }

        int count = await _context.UserNotifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == user.Id && !n.IsRead);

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

        UserNotification? row = await _context.UserNotifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == user.Id);
        if (row == null)
        {
            return NotFound();
        }

        if (!await CanMarkAsReadAsync(row))
        {
            TempData["Error"] = "لا يمكن تعليم تنبيه المهمة كمقروء قبل إنجاز المهمة.";
            return RedirectToNotifications(returnUrl);
        }

        row.IsRead = true;
        row.ReadAt = DateTime.Now;
        await _context.SaveChangesAsync();

        return RedirectToNotifications(returnUrl);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkReadSelected(
        int[]? ids,
        string? returnUrl = null)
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
            return RedirectToNotifications(returnUrl);
        }

        List<UserNotification> rows = await _context.UserNotifications
            .Where(n => selected.Contains(n.Id) && n.UserId == user.Id && !n.IsRead)
            .ToListAsync();
        Dictionary<int, CompanyEmployeeTaskStatus> taskStatuses = await LoadRelatedTaskStatusesAsync(rows);

        int marked = 0;
        int blocked = 0;
        DateTime readAt = DateTime.Now;
        foreach (UserNotification row in rows)
        {
            int? taskId = EmployeeNotificationReadRules.TryParseErpTaskId(row.Key);
            CompanyEmployeeTaskStatus? status = taskId is int id && taskStatuses.TryGetValue(id, out CompanyEmployeeTaskStatus s)
                ? s
                : null;
            if (!EmployeeNotificationReadRules.CanMarkAsRead(row, status))
            {
                blocked++;
                continue;
            }

            row.IsRead = true;
            row.ReadAt = readAt;
            marked++;
        }

        if (marked > 0)
        {
            await _context.SaveChangesAsync();
        }

        if (marked > 0 && blocked > 0)
        {
            TempData["Success"] = $"تم تعليم {marked} تنبيهاً كمقروء. بقي {blocked} تنبيه مهمة حتى إنجازها.";
        }
        else if (marked > 0)
        {
            TempData["Success"] = $"تم تعليم {marked} تنبيهاً كمقروء.";
        }
        else if (blocked > 0)
        {
            TempData["Error"] = "لا يمكن تعليم تنبيه المهمة كمقروء قبل إنجاز المهمة.";
        }
        else
        {
            TempData["Info"] = "التنبيهات المحددة مقروءة مسبقاً.";
        }

        return RedirectToNotifications(returnUrl);
    }

    [HttpGet]
    public async Task<IActionResult> Open(int id)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        UserNotification? row = await _context.UserNotifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == user.Id);
        if (row == null)
        {
            return NotFound();
        }

        // لا تُعلَّم المهمة كمقروءة تلقائياً إلا بعد إنجازها.
        if (!row.IsRead && await CanMarkAsReadAsync(row))
        {
            row.IsRead = true;
            row.ReadAt = DateTime.Now;
            await _context.SaveChangesAsync();
        }

        string? targetUrl = ResolveNotificationTargetUrl(row);
        if (!string.IsNullOrWhiteSpace(targetUrl) && Url.IsLocalUrl(targetUrl))
        {
            return Redirect(targetUrl);
        }

        return RedirectToAction(nameof(Index));
    }

    private IActionResult RedirectToNotifications(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToRoute("employee-notifications");
    }

    private async Task<bool> CanMarkAsReadAsync(UserNotification notification)
    {
        int? taskId = EmployeeNotificationReadRules.TryParseErpTaskId(notification.Key);
        CompanyEmployeeTaskStatus? status = null;
        if (taskId is int id)
        {
            status = await _context.CompanyEmployeeTasks.AsNoTracking()
                .Where(t => t.Id == id)
                .Select(t => (CompanyEmployeeTaskStatus?)t.Status)
                .FirstOrDefaultAsync();
        }

        return EmployeeNotificationReadRules.CanMarkAsRead(notification, status);
    }

    private async Task<Dictionary<int, CompanyEmployeeTaskStatus>> LoadRelatedTaskStatusesAsync(
        IReadOnlyList<UserNotification> notifications)
    {
        List<int> taskIds = notifications
            .Select(n => EmployeeNotificationReadRules.TryParseErpTaskId(n.Key))
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        if (taskIds.Count == 0)
        {
            return new Dictionary<int, CompanyEmployeeTaskStatus>();
        }

        return await _context.CompanyEmployeeTasks.AsNoTracking()
            .Where(t => taskIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Status);
    }

    private string? ResolveNotificationTargetUrl(UserNotification notification)
    {
        return notification.Type switch
        {
            NotificationType.ErpTaskAssigned => Url.RouteUrl("employee-my-tasks"),
            NotificationType.ErpRewardPenaltyReviewed => Url.RouteUrl("employee-my-payroll"),
            _ => Url.RouteUrl("employee-notifications"),
        };
    }
}
