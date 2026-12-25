using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services.Auth;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

/// <summary>
/// طلبات استعادة كلمة المرور لموظفي ومشتركي الشركة (مدير الشركة).
/// </summary>
[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
[Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.PasswordResets)]
public class JoinRequestsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IPasswordResetAudienceDirectory _audienceDirectory;
    private readonly ILogger<JoinRequestsController> _logger;

    public JoinRequestsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IPasswordResetAudienceDirectory audienceDirectory,
        ILogger<JoinRequestsController> logger)
    {
        _context = context;
        _userManager = userManager;
        _audienceDirectory = audienceDirectory;
        _logger = logger;
    }

    public IActionResult Index(int? openRequest = null) =>
        RedirectToRoute("networkManager-joinRequests-passwordResets", new
        {
            action = nameof(PasswordResets),
            openRequest
        });

    [HttpGet]
    public IActionResult Details(int id) =>
        RedirectToRoute("networkManager-joinRequests-passwordResets", new
        {
            action = nameof(PasswordResets),
            openRequest = id
        });

    [HttpGet]
    public IActionResult UpdateStatus()
    {
        TempData["Error"] = "هذه العملية خاصة بمدير النظام. تم إعادتك إلى صفحة طلبات استعادة كلمة المرور.";
        return RedirectToRoute("networkManager-joinRequests-passwordResets", new { action = nameof(PasswordResets) });
    }

    /// <summary>
    /// طلبات يدوية من موظفي/مشتركي الشركة فقط (فلتر الشبكة يطبّق تلقائياً).
    /// </summary>
    public async Task<IActionResult> PasswordResets(PasswordResetStatus? status = null, int? openRequest = null)
    {
        HashSet<string> companyScopedUserIds =
            await _audienceDirectory.GetRequesterUserIdsAsync(PasswordResetAudience.CompanyAdmin);

        IQueryable<PasswordResetRequest> query = _audienceDirectory.FilterRequestsForAudience(
            _context.PasswordResetRequests
                .Include(p => p.User)
                .Include(p => p.ProcessedByUser),
            PasswordResetAudience.CompanyAdmin,
            companyScopedUserIds);

        if (status.HasValue)
        {
            query = query.Where(p => p.Status == status.Value);
        }

        List<PasswordResetRequest> requests = await query
            .OrderByDescending(p => p.CreatedDate)
            .Take(300)
            .ToListAsync();

        ViewBag.SelectedStatus = status;
        ViewBag.OpenRequestId = openRequest;
        ViewBag.PendingCount = await _audienceDirectory.FilterRequestsForAudience(
                _context.PasswordResetRequests,
                PasswordResetAudience.CompanyAdmin,
                companyScopedUserIds)
            .CountAsync(p => p.Status == PasswordResetStatus.Pending);

        return View(requests);
    }

    public async Task<IActionResult> PasswordResetDetails(int id)
    {
        PasswordResetRequest? request = await _context.PasswordResetRequests.FindAsync(id);
        if (request == null)
        {
            return NotFound();
        }

        return RedirectToRoute("networkManager-joinRequests-passwordResets", new
        {
            action = nameof(PasswordResets),
            openRequest = id
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetUserPassword(int requestId, string newPassword)
    {
        HashSet<string> companyScopedUserIds =
            await _audienceDirectory.GetRequesterUserIdsAsync(PasswordResetAudience.CompanyAdmin);

        PasswordResetRequest? request = await _audienceDirectory.FilterRequestsForAudience(
                _context.PasswordResetRequests.Include(p => p.User),
                PasswordResetAudience.CompanyAdmin,
                companyScopedUserIds)
            .FirstOrDefaultAsync(p => p.Id == requestId);

        if (request == null || request.User == null)
        {
            return NotFound();
        }

        IReadOnlyList<string> passwordErrors = AccountPasswordPolicy.Validate(request.User, newPassword);
        if (passwordErrors.Count > 0)
        {
            TempData["Error"] = passwordErrors[0];
            return RedirectToRoute("networkManager-joinRequests-passwordResets", new { action = nameof(PasswordResets) });
        }

        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        string token = await _userManager.GeneratePasswordResetTokenAsync(request.User);
        IdentityResult result = await _userManager.ResetPasswordAsync(request.User, token, newPassword);

        if (result.Succeeded)
        {
            request.Status = PasswordResetStatus.Completed;
            request.ProcessedDate = DateTime.Now;
            request.ProcessedByUserId = currentUser?.Id;
            request.VerificationCode = null;
            await _context.SaveChangesAsync();

            _logger.LogInformation(
                "CompanyAdmin reset password for user {UserId} from request {RequestId}",
                request.UserId,
                request.Id);

            TempData["Success"] = AppMessages.OperationSuccess;
        }
        else
        {
            TempData["Error"] = "فشل في إعادة تعيين كلمة المرور: " + string.Join(", ", result.Errors.Select(e => e.Description));
        }

        return RedirectToRoute("networkManager-joinRequests-passwordResets", new { action = nameof(PasswordResets) });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectPasswordReset(int requestId, string? notes)
    {
        HashSet<string> companyScopedUserIds =
            await _audienceDirectory.GetRequesterUserIdsAsync(PasswordResetAudience.CompanyAdmin);

        PasswordResetRequest? request = await _audienceDirectory.FilterRequestsForAudience(
                _context.PasswordResetRequests,
                PasswordResetAudience.CompanyAdmin,
                companyScopedUserIds)
            .FirstOrDefaultAsync(p => p.Id == requestId);
        if (request == null)
        {
            return NotFound();
        }

        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        request.Status = PasswordResetStatus.Cancelled;
        request.Notes = string.IsNullOrWhiteSpace(notes) ? request.Notes : notes.Trim();
        request.ProcessedDate = DateTime.Now;
        request.ProcessedByUserId = currentUser?.Id;
        await _context.SaveChangesAsync();

        _logger.LogInformation("CompanyAdmin rejected password reset request {RequestId}", requestId);
        TempData["Success"] = AppMessages.OperationSuccess;
        return RedirectToRoute("networkManager-joinRequests-passwordResets", new { action = nameof(PasswordResets) });
    }
}
