using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services.Auth;

namespace RadaTik.Areas.SystemAdmin.Controllers;

[Area("SystemAdmin")]
[Authorize(Roles = RoleNames.SystemAdministrator)]
public class PasswordResetRequestsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IPasswordResetAudienceDirectory _audienceDirectory;
    private readonly ILogger<PasswordResetRequestsController> _logger;

    public PasswordResetRequestsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IPasswordResetAudienceDirectory audienceDirectory,
        ILogger<PasswordResetRequestsController> logger)
    {
        _context = context;
        _userManager = userManager;
        _audienceDirectory = audienceDirectory;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(PasswordResetStatus? status = null)
    {
        ViewData["Title"] = "طلبات إعادة تعيين كلمة المرور";

        HashSet<string> escalatedUserIds =
            await _audienceDirectory.GetRequesterUserIdsAsync(PasswordResetAudience.SystemAdmin);

        IQueryable<PasswordResetRequest> query = _audienceDirectory.FilterRequestsForAudience(
            _context.PasswordResetRequests
                .Include(p => p.User)
                .Include(p => p.ProcessedByUser),
            PasswordResetAudience.SystemAdmin,
            escalatedUserIds);

        if (status.HasValue)
        {
            query = query.Where(p => p.Status == status.Value);
        }

        List<PasswordResetRequest> items = await query
            .OrderByDescending(p => p.CreatedDate)
            .Take(300)
            .ToListAsync();

        Dictionary<string, string> roleLabels = new(StringComparer.OrdinalIgnoreCase);
        foreach (PasswordResetRequest item in items.Where(i => i.User != null))
        {
            string userId = item.UserId;
            if (roleLabels.ContainsKey(userId))
            {
                continue;
            }

            IList<string> roles = await _userManager.GetRolesAsync(item.User!);
            roleLabels[userId] =
                roles.Contains(RoleNames.CollectionPoint) ? "نقطة تحصيل" :
                roles.Contains(RoleNames.NetworkAdministrator) ? "مدير شركة" :
                roles.Contains(RoleNames.SystemEmployee) ? "موظف نظام" :
                roles.Contains(RoleNames.CompanyEmployee) || roles.Contains(RoleNames.EmployeeLegacy) ? "موظف" :
                "مستخدم";
        }

        ViewBag.SelectedStatus = status;
        ViewBag.PasswordResetRoleLabels = roleLabels;
        return View(items);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetUserPassword(int requestId, string newPassword)
    {
        HashSet<string> escalatedUserIds =
            await _audienceDirectory.GetRequesterUserIdsAsync(PasswordResetAudience.SystemAdmin);

        PasswordResetRequest? request = await _audienceDirectory.FilterRequestsForAudience(
                _context.PasswordResetRequests.Include(p => p.User),
                PasswordResetAudience.SystemAdmin,
                escalatedUserIds)
            .FirstOrDefaultAsync(p => p.Id == requestId);

        if (request == null || request.User == null)
        {
            if (IsAjaxRequest())
            {
                return Json(new { ok = false, message = "الطلب غير موجود." });
            }

            return NotFound();
        }

        IReadOnlyList<string> passwordErrors = AccountPasswordPolicy.Validate(request.User, newPassword);
        if (passwordErrors.Count > 0)
        {
            if (IsAjaxRequest())
            {
                return Json(new { ok = false, message = passwordErrors[0] });
            }

            TempData["Error"] = passwordErrors[0];
            return RedirectToRoute("systemAdmin-passwordResetRequests");
        }

        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        string token = await _userManager.GeneratePasswordResetTokenAsync(request.User);
        IdentityResult result = await _userManager.ResetPasswordAsync(request.User, token, newPassword);

        if (!result.Succeeded)
        {
            if (IsAjaxRequest())
            {
                return Json(new { ok = false, message = "فشل تغيير كلمة المرور: " + string.Join(", ", result.Errors.Select(e => e.Description)) });
            }

            TempData["Error"] = "فشل تغيير كلمة المرور: " + string.Join(", ", result.Errors.Select(e => e.Description));
            return RedirectToRoute("systemAdmin-passwordResetRequests");
        }

        request.Status = PasswordResetStatus.Completed;
        request.ProcessedDate = DateTime.Now;
        request.ProcessedByUserId = currentUser?.Id;
        request.VerificationCode = null;
        request.Notes = $"تم تغيير كلمة المرور بواسطة مدير النظام بتاريخ {DateTime.Now:yyyy/MM/dd HH:mm}.";
        await _context.SaveChangesAsync();

        _logger.LogInformation("SystemAdmin reset password for user {UserId} from request {RequestId}", request.UserId, request.Id);
        if (IsAjaxRequest())
        {
            return Json(new { ok = true, message = "تم تغيير كلمة المرور بنجاح." });
        }

        TempData["Success"] = AppMessages.OperationSuccess;
        return RedirectToRoute("systemAdmin-passwordResetRequests");
    }

    [HttpGet]
    public IActionResult ResetUserPassword()
    {
        TempData["Error"] = "العملية غير صالحة عبر الرابط المباشر. استخدم زر الحفظ من صفحة الطلبات.";
        return RedirectToRoute("systemAdmin-passwordResetRequests");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int requestId, string? notes)
    {
        HashSet<string> escalatedUserIds =
            await _audienceDirectory.GetRequesterUserIdsAsync(PasswordResetAudience.SystemAdmin);

        PasswordResetRequest? request = await _audienceDirectory.FilterRequestsForAudience(
                _context.PasswordResetRequests,
                PasswordResetAudience.SystemAdmin,
                escalatedUserIds)
            .FirstOrDefaultAsync(p => p.Id == requestId);

        if (request == null)
        {
            if (IsAjaxRequest())
            {
                return Json(new { ok = false, message = "الطلب غير موجود." });
            }

            return NotFound();
        }

        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        request.Status = PasswordResetStatus.Cancelled;
        request.ProcessedDate = DateTime.Now;
        request.ProcessedByUserId = currentUser?.Id;
        request.Notes = string.IsNullOrWhiteSpace(notes) ? "تم رفض الطلب من مدير النظام." : notes.Trim();
        await _context.SaveChangesAsync();

        if (IsAjaxRequest())
        {
            return Json(new { ok = true, message = "تم رفض الطلب." });
        }

        TempData["Success"] = AppMessages.OperationSuccess;
        return RedirectToRoute("systemAdmin-passwordResetRequests");
    }

    private bool IsAjaxRequest()
    {
        return string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);
    }
}
