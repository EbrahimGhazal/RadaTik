using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Domain.MikroTikProgramming;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.MikroTikProgramming;
using global::RadaTik.Data;
using global::RadaTik.Helpers;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.CompanyEmployee},{RoleNames.EmployeeLegacy}")]
public class MikroTikProgrammingController : Controller
{
    private const string ViewsRoot = "~/Areas/CompanyAdmin/Views/MikroTikProgramming/";

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IMikroTikProgrammingService _programming;

    public MikroTikProgrammingController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IMikroTikProgrammingService programming)
    {
        _db = db;
        _userManager = userManager;
        _programming = programming;
    }

    private string CurrentArea => RouteData.Values["area"]?.ToString() ?? "CompanyAdmin";

    private bool IsEmployeeArea =>
        string.Equals(CurrentArea, "CompanyEmployee", StringComparison.OrdinalIgnoreCase);

    private string RouteName =>
        IsEmployeeArea ? "employee-mikrotik-programming" : "networkManager-mikrotik-programming";

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!await TryPrepareAsync(requireGenerate: false, ct))
        {
            return await LockedOrForbidAsync(ct);
        }

        ViewData["Title"] = "برمجة MikroTik";
        ViewBag.Scenarios = MikroTikScenarioCatalog.All;
        ViewBag.Projects = await _programming.ListAsync((int)ViewBag.CompanyNetworkId, ct);
        return ProgramView("Index");
    }

    [HttpGet]
    public async Task<IActionResult> Wizard(string? scenario, int? id, CancellationToken ct)
    {
        if (!await TryPrepareAsync(requireGenerate: true, ct))
        {
            return await LockedOrForbidAsync(ct);
        }

        MikroTikProgramIntent intent;
        if (id is > 0)
        {
            MikroTikProgramProject? project = await _programming.GetAsync((int)ViewBag.CompanyNetworkId, id.Value, ct);
            if (project == null)
            {
                TempData["Error"] = "المشروع غير موجود.";
                return RedirectToProgram(nameof(Index));
            }

            intent = MikroTikProgrammingService.DeserializeIntent(project.IntentJson);
            ViewBag.ProjectId = project.Id;
        }
        else
        {
            intent = _programming.CreateDefaultIntent(scenario ?? MikroTikScenarioKeys.PppoeServer);
            if (intent.ImportCompanyProfiles)
            {
                IReadOnlyList<SpeedProfileIntent> profiles =
                    await _programming.LoadCompanyProfilesAsync((int)ViewBag.CompanyNetworkId, ct);
                if (profiles.Count > 0)
                {
                    intent.Pppoe.Profiles = profiles.ToList();
                }
            }
        }

        ViewData["Title"] = "معالج برمجة MikroTik";
        ViewBag.Boards = MikroTikBoardCatalog.Models;
        ViewBag.Themes = HotspotThemeCatalog.All;
        ViewBag.Scenario = MikroTikScenarioCatalog.Get(intent.ScenarioKey);
        return ProgramView("Wizard", intent);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate(MikroTikProgramIntent intent, int? projectId, string? lanPortsCsv, string? profileLines, CancellationToken ct)
    {
        if (!await TryPrepareAsync(requireGenerate: true, ct))
        {
            return await LockedOrForbidAsync(ct);
        }

        ApplyCsv(intent, lanPortsCsv, profileLines);

        try
        {
            ApplicationUser user = (await _userManager.GetUserAsync(User))!;
            MikroTikProgramProject project = await _programming.SaveGeneratedAsync(
                (int)ViewBag.CompanyNetworkId, user.Id, intent, projectId, ct);
            TempData["Success"] = "تم توليد السكربت. راجعه ثم نفّذه داخل MikroTik فقط.";
            return RedirectToProgram(nameof(Review), new { id = project.Id });
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            ViewData["Title"] = "معالج برمجة MikroTik";
            ViewBag.Boards = MikroTikBoardCatalog.Models;
            ViewBag.Themes = HotspotThemeCatalog.All;
            ViewBag.Scenario = MikroTikScenarioCatalog.Get(intent.ScenarioKey);
            ViewBag.ProjectId = projectId;
            return ProgramView("Wizard", intent);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Review(int id, CancellationToken ct)
    {
        if (!await TryPrepareAsync(requireGenerate: false, ct))
        {
            return await LockedOrForbidAsync(ct);
        }

        MikroTikProgramProject? project = await _programming.GetAsync((int)ViewBag.CompanyNetworkId, id, ct);
        if (project == null)
        {
            TempData["Error"] = "المشروع غير موجود.";
            return RedirectToProgram(nameof(Index));
        }

        ViewData["Title"] = project.Title;
        return ProgramView("Review", project);
    }

    [HttpGet]
    public async Task<IActionResult> Download(int id, CancellationToken ct)
    {
        if (!await TryPrepareAsync(requireGenerate: false, ct))
        {
            return await LockedOrForbidAsync(ct);
        }

        MikroTikProgramProject? project = await _programming.GetAsync((int)ViewBag.CompanyNetworkId, id, ct);
        if (project == null)
        {
            return NotFound();
        }

        string fileName = $"radatik-{project.ScenarioKey}-{project.Id}.rsc";
        return File(Encoding.UTF8.GetBytes(project.ScriptBody), "text/plain; charset=utf-8", fileName);
    }

    [HttpGet]
    public async Task<IActionResult> DownloadHotspotTheme(int id, CancellationToken ct)
    {
        if (!await TryPrepareAsync(requireGenerate: false, ct))
        {
            return await LockedOrForbidAsync(ct);
        }

        MikroTikProgramProject? project = await _programming.GetAsync((int)ViewBag.CompanyNetworkId, id, ct);
        if (project == null)
        {
            return NotFound();
        }

        MikroTikProgramIntent intent = MikroTikProgrammingService.DeserializeIntent(project.IntentJson);
        HotspotThemeDefinition theme = HotspotThemeCatalog.Get(intent.Hotspot.ThemeKey);
        string html = HotspotThemeCatalog.BuildLoginHtml(theme, intent.Identity);
        return File(Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8", "login.html");
    }

    [HttpGet]
    public async Task<IActionResult> Projects(CancellationToken ct)
    {
        if (!await TryPrepareAsync(requireGenerate: false, ct))
        {
            return await LockedOrForbidAsync(ct);
        }

        ViewData["Title"] = "مشاريع برمجة MikroTik";
        return ProgramView("Projects", await _programming.ListAsync((int)ViewBag.CompanyNetworkId, ct));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        if (!await TryPrepareAsync(requireGenerate: false, ct, requireManage: true))
        {
            return await LockedOrForbidAsync(ct);
        }

        await _programming.DeleteAsync((int)ViewBag.CompanyNetworkId, id, ct);
        TempData["Success"] = "تم حذف المشروع.";
        return RedirectToProgram(nameof(Projects));
    }

    private async Task<bool> TryPrepareAsync(CancellationToken ct, bool requireGenerate = false, bool requireManage = false) =>
        await TryPrepareAsync(requireGenerate, ct, requireManage);

    private async Task<bool> TryPrepareAsync(bool requireGenerate, CancellationToken ct, bool requireManage = false)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user?.NetworkId == null)
        {
            return false;
        }

        int? selected = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user) ?? user.NetworkId;
        if (!selected.HasValue)
        {
            return false;
        }

        int companyId = await _programming.ResolveCompanyNetworkIdAsync(selected.Value, ct);
        ViewBag.CompanyNetworkId = companyId;
        ViewBag.ProgramRoute = RouteName;
        ViewBag.ProgramArea = CurrentArea;
        ViewBag.CanGenerate = User.IsInRole(RoleNames.NetworkAdministrator)
            || await HasPermissionAsync("MikroTikProgramming.Generate");
        ViewBag.CanManage = User.IsInRole(RoleNames.NetworkAdministrator)
            || await HasPermissionAsync("MikroTikProgramming.Manage");

        bool entitled = User.IsInRole(RoleNames.SystemAdministrator)
            || await _programming.HasActiveSubscriptionAsync(companyId, ct);
        ViewBag.Entitled = entitled;
        if (!entitled)
        {
            return false;
        }

        if (requireManage && ViewBag.CanManage is not true)
        {
            return false;
        }

        if (requireGenerate && ViewBag.CanGenerate is not true)
        {
            return false;
        }

        if (!User.IsInRole(RoleNames.NetworkAdministrator)
            && !User.IsInRole(RoleNames.SystemAdministrator)
            && !await HasPermissionAsync("MikroTikProgramming.View")
            && !await HasPermissionAsync("MikroTikProgramming.Generate"))
        {
            return false;
        }

        return true;
    }

    private async Task<IActionResult> LockedOrForbidAsync(CancellationToken ct)
    {
        if (ViewBag.Entitled is false)
        {
            ViewData["Title"] = "برمجة MikroTik";
            ViewBag.IsCompanyAdmin = User.IsInRole(RoleNames.NetworkAdministrator);
            return ProgramView("Locked");
        }

        await Task.CompletedTask;
        return Forbid();
    }

    private async Task<bool> HasPermissionAsync(string key)
    {
        var permissions = HttpContext.RequestServices.GetRequiredService<global::RadaTik.Services.IPermissionService>();
        return await permissions.HasPermissionAsync(User, key);
    }

    private ViewResult ProgramView(string name, object? model = null) =>
        model is null ? View(ViewsRoot + name + ".cshtml") : View(ViewsRoot + name + ".cshtml", model);

    private RedirectToRouteResult RedirectToProgram(string action, object? values = null)
    {
        var dict = values == null
            ? new RouteValueDictionary()
            : new RouteValueDictionary(values);
        dict["action"] = action;
        return RedirectToRoute(RouteName, dict);
    }

    private static void ApplyCsv(MikroTikProgramIntent intent, string? lanPortsCsv, string? profileLines)
    {
        if (!string.IsNullOrWhiteSpace(lanPortsCsv))
        {
            intent.LanPorts = lanPortsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        }

        if (string.IsNullOrWhiteSpace(profileLines))
        {
            return;
        }

        var profiles = new List<SpeedProfileIntent>();
        foreach (string line in profileLines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = line.Split('|', StringSplitOptions.TrimEntries);
            if (parts.Length < 2)
            {
                continue;
            }

            profiles.Add(new SpeedProfileIntent
            {
                Name = parts[0],
                RateLimit = parts[1],
                OnlyOne = true
            });
        }

        if (profiles.Count > 0)
        {
            intent.Pppoe.Profiles = profiles;
        }
    }
}
