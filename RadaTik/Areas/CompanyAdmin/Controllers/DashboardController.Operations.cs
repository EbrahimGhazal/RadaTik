using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using global::RadaTik.Constants;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Services.Dashboard;
using global::RadaTik.ViewModels.UI;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class DashboardController
{
    /// <summary>
    /// مركز العمليات — مهام يومية: منتهون، طلبات، تجديد، مشترك جديد.
    /// </summary>
    public async Task<IActionResult> Operations()
    {
        ViewData["Title"] = "مركز العمليات";
        ViewData["BodyClass"] = "manager-dashboard-page operations-hub-page";

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null || !user.NetworkId.HasValue)
        {
            TempData["Info"] = "يرجى إنشاء شبكة أولاً قبل البدء في استخدام النظام";
            return RedirectToAction("Create", "Network", new { area = "CompanyAdmin" });
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        CompanyAdminOperationsSnapshot ops = await _dashboardQuery.GetOperationsSnapshotAsync(networkId.Value);

        var model = new OperationsHubViewModel
        {
            ExpiredSubscriptions = ops.ExpiredSubscriptions,
            ExpiringInWeek = ops.ExpiringInWeek,
            PendingRequests = ops.PendingRequests,
            PendingEmployeeApprovals = ops.PendingEmployeeApprovals,
            PendingRenewalRequests = ops.PendingRenewalRequests,
            PendingClientTopUps = ops.PendingClientTopUps
        };

        return View("~/Areas/CompanyAdmin/Views/Dashboard/Operations.cshtml", model);
    }
}
