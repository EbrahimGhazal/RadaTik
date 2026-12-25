using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services.CollectionPoint;

namespace RadaTik.Areas.SystemAdmin.Controllers;

[Area("SystemAdmin")]
[Authorize(Roles = RoleNames.SystemAdministrator)]
public class CollectionPointTopUpRequestsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICollectionPointTopUpApprovalService _approvalService;

    public CollectionPointTopUpRequestsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        ICollectionPointTopUpApprovalService approvalService)
    {
        _context = context;
        _userManager = userManager;
        _approvalService = approvalService;
    }

    /// <summary>
    /// طلبات تغذية رصيد نقاط التحصيل الموجهة لمدير النظام
    /// </summary>
    [HttpGet]
    public IActionResult Index(CollectionPointTopUpStatus? status = null)
    {
        // Backward compatibility: redirect to the consolidated page
        return RedirectToFundingRequestsIndex(status);
    }

    [HttpGet]
    public async Task<IActionResult> LegacyIndex(CollectionPointTopUpStatus? status = null)
    {
        ViewData["Title"] = "طلبات تغذية رصيد نقاط التحصيل (مدير النظام)";

        IQueryable<CollectionPointTopUpRequest> query = _context.CollectionPointTopUpRequests
            .Include(r => r.CollectionPointAccount)
                .ThenInclude(a => a!.User)
            .Include(r => r.CollectionPointAccount)
                .ThenInclude(a => a!.Network)
            .Include(r => r.PaymentMethod)
            .Include(r => r.RequestedByUser)
            .Include(r => r.TargetNetwork)
            .Where(r => r.RequestTargetType == CollectionPointTopUpTarget.SystemAdmin)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(r => r.Status == status.Value);
        }

        List<CollectionPointTopUpRequest> list = await query.OrderByDescending(r => r.RequestedAt).Take(200).ToListAsync();
        ViewBag.Items = list;
        ViewBag.SelectedStatus = status;
        ViewBag.PendingCount = await _context.CollectionPointTopUpRequests
            .CountAsync(r => r.RequestTargetType == CollectionPointTopUpTarget.SystemAdmin && r.Status == CollectionPointTopUpStatus.Pending);

        return View("Index");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, string? adminNotes = null)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        if (currentUser == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        CollectionPointTopUpApprovalResult result =
            await _approvalService.ApproveSystemAdminAsync(id, currentUser.Id, adminNotes);

        if (result.NotFound)
        {
            return NotFound();
        }

        if (!string.IsNullOrWhiteSpace(result.InfoMessage))
        {
            TempData["Error"] = result.InfoMessage;
            return RedirectToFundingRequestsIndex(CollectionPointTopUpStatus.Pending);
        }

        if (!result.Success)
        {
            TempData["Error"] = result.ErrorMessage ?? "تعذر تنفيذ الموافقة.";
            return RedirectToFundingRequestsIndex(CollectionPointTopUpStatus.Pending);
        }

        TempData["Success"] =
            $"تمت الموافقة على الطلب وإضافة {result.Amount:N0} ل.س إلى رصيد نقطة التحصيل.";
        return RedirectToFundingRequestsIndex(CollectionPointTopUpStatus.Pending);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? adminNotes = null)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        if (currentUser == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        CollectionPointTopUpApprovalResult result =
            await _approvalService.RejectSystemAdminAsync(id, currentUser.Id, adminNotes);

        if (result.NotFound)
        {
            return NotFound();
        }

        if (!string.IsNullOrWhiteSpace(result.InfoMessage))
        {
            TempData["Error"] = result.InfoMessage;
            return RedirectToFundingRequestsIndex(CollectionPointTopUpStatus.Pending);
        }

        if (!result.Success)
        {
            TempData["Error"] = result.ErrorMessage ?? "تعذر رفض الطلب.";
            return RedirectToFundingRequestsIndex(CollectionPointTopUpStatus.Pending);
        }

        TempData["Success"] = AppMessages.OperationSuccess;
        return RedirectToFundingRequestsIndex(CollectionPointTopUpStatus.Pending);
    }

    /// <summary>
    /// يمنع تسرّب action الحالي (مثل Approve) إلى مسار fundingRequests/{action}.
    /// </summary>
    private IActionResult RedirectToFundingRequestsIndex(CollectionPointTopUpStatus? collectionPointStatus = null) =>
        RedirectToAction(
            "Index",
            "FundingRequests",
            new
            {
                area = "SystemAdmin",
                tab = "collectionPoints",
                collectionPointStatus
            });
}
