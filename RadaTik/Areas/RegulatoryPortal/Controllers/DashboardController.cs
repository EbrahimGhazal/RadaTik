using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Filters;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Regulatory;

namespace RadaTik.Areas.RegulatoryPortal.Controllers;

[Area("RegulatoryPortal")]
[Authorize(Roles = RoleNames.RegulatoryViewer)]
[ServiceFilter(typeof(RegulatoryReadOnlyFilter))]
public class DashboardController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IRegulatoryAccessService _regulatory;

    public DashboardController(UserManager<ApplicationUser> userManager, IRegulatoryAccessService regulatory)
    {
        _userManager = userManager;
        _regulatory = regulatory;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        var access = await _regulatory.GetActiveAccessForUserAsync(user.Id, ct);
        if (!access.Ok || access.Account == null)
        {
            TempData["Error"] = access.Message;
            return View("Denied");
        }

        RegulatoryPortalDashboard? dash = await _regulatory.GetPortalDashboardAsync(user.Id, ct);
        if (dash == null)
        {
            return View("Denied");
        }

        await _regulatory.LogAccessAsync(
            access.Account.CompanyNetworkId,
            user.Id,
            user.UserName,
            "ViewDashboard",
            path: Request.Path,
            summary: "عرض لوحة الهيئة الناظمة",
            ct: ct);

        ViewData["Title"] = "بوابة الهيئة الناظمة";
        return View(dash);
    }

    [HttpGet]
    public async Task<IActionResult> Sectors(CancellationToken ct) =>
        await ListAsync("Sectors", "المرسلات / الأبراج", async (uid, token) =>
        {
            IReadOnlyList<RegulatoryPortalSectorRow> rows = await _regulatory.GetPortalSectorsAsync(uid, token);
            return View("Sectors", rows);
        }, ct);

    [HttpGet]
    public async Task<IActionResult> Servers(CancellationToken ct) =>
        await ListAsync("Servers", "السيرفرات", async (uid, token) =>
        {
            IReadOnlyList<RegulatoryPortalServerRow> rows = await _regulatory.GetPortalServersAsync(uid, token);
            return View("Servers", rows);
        }, ct);

    [HttpGet]
    public async Task<IActionResult> Clients(CancellationToken ct) =>
        await ListAsync("Clients", "المشتركون", async (uid, token) =>
        {
            IReadOnlyList<RegulatoryPortalClientRow> rows = await _regulatory.GetPortalClientsAsync(uid, token);
            return View("Clients", rows);
        }, ct);

    [HttpGet]
    public async Task<IActionResult> Employees(CancellationToken ct) =>
        await ListAsync("Employees", "الموظفون", async (uid, token) =>
        {
            IReadOnlyList<RegulatoryPortalEmployeeRow> rows = await _regulatory.GetPortalEmployeesAsync(uid, token);
            return View("Employees", rows);
        }, ct);

    private async Task<IActionResult> ListAsync(
        string resource,
        string title,
        Func<string, CancellationToken, Task<IActionResult>> build,
        CancellationToken ct)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        var access = await _regulatory.GetActiveAccessForUserAsync(user.Id, ct);
        if (!access.Ok || access.Account == null)
        {
            TempData["Error"] = access.Message;
            return View("Denied");
        }

        await _regulatory.LogAccessAsync(
            access.Account.CompanyNetworkId,
            user.Id,
            user.UserName,
            "View" + resource,
            resourceType: resource,
            path: Request.Path,
            summary: $"عرض {title}",
            ct: ct);

        ViewData["Title"] = title;
        return await build(user.Id, ct);
    }
}
