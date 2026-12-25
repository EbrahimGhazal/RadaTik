using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.Calibration;
using RadaTik.ViewModels;
using RadaTik.ViewModels.Calibration;

namespace RadaTik.Controllers;

[Authorize(Roles = "SystemAdministrator,NetworkAdministrator,CompanyEmployee,Employee")]
[Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Receivers)]
public partial class AntennaCalibrationController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILineOfSightAnalysisService _lineOfSight;
    private readonly ICalibrationSessionStore _sessions;
    private readonly ICalibrationScenarioService _scenarios;

    public AntennaCalibrationController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        ILineOfSightAnalysisService lineOfSight,
        ICalibrationSessionStore sessions,
        ICalibrationScenarioService scenarios)
    {
        _context = context;
        _userManager = userManager;
        _lineOfSight = lineOfSight;
        _sessions = sessions;
        _scenarios = scenarios;
    }

    [RequirePermission("Receivers.View")]
    public async Task<IActionResult> Index(string? code, int? scenarioId, int? sectorId, int? receiverId, CancellationToken ct)
    {
        CalibrationIndexViewModel vm = await BuildIndexModelAsync(code, scenarioId, sectorId, receiverId, ct);
        return View("~/Views/AntennaCalibration/Index.cshtml", vm);
    }

    [RequirePermission("Receivers.View")]
    public async Task<IActionResult> Scenarios(CancellationToken ct)
    {
        int networkId = await RequireNetworkIdAsync();
        IReadOnlyList<CalibrationScenario> list = await _scenarios.ListAsync(networkId, ct);
        return View("~/Views/AntennaCalibration/Scenarios.cshtml", list);
    }

    [HttpGet]
    [RequirePermission("Receivers.View")]
    public async Task<IActionResult> EditScenario(int? id, CancellationToken ct)
    {
        int networkId = await RequireNetworkIdAsync();
        await _scenarios.EnsureDefaultsAsync(networkId, ct);
        CalibrationScenarioEditViewModel vm;
        if (id is > 0)
        {
            CalibrationScenario? row = await _scenarios.GetAsync(networkId, id.Value, ct)
                ?? throw new InvalidOperationException("السيناريو غير موجود.");
            vm = ToEditVm(row);
        }
        else
        {
            vm = new CalibrationScenarioEditViewModel();
        }

        return View("~/Views/AntennaCalibration/EditScenario.cshtml", vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("Receivers.View")]
    public async Task<IActionResult> SaveScenario(CalibrationScenarioEditViewModel model, CancellationToken ct)
    {
        int networkId = await RequireNetworkIdAsync();
        CalibrationScenario entity = new()
        {
            Id = model.Id,
            NetworkId = networkId,
            Name = model.Name,
            Description = model.Description,
            IsDefault = model.IsDefault,
            IsActive = true,
            CrewMode = model.CrewMode,
            AimMode = model.AimMode,
            AuthMode = model.AuthMode,
            DisplayMode = model.DisplayMode,
            SuccessMode = model.SuccessMode,
            MinSignalDbm = model.MinSignalDbm,
            PeakHoldSeconds = model.PeakHoldSeconds,
            RequireIpOrMac = model.RequireIpOrMac,
            ShowSnrCcq = model.ShowSnrCcq,
            ShowLosHint = model.ShowLosHint,
            ShowGeometryTargets = model.ShowGeometryTargets,
            SortOrder = model.SortOrder
        };

        if (model.Id > 0)
        {
            await _scenarios.UpdateAsync(entity, ct);
        }
        else
        {
            await _scenarios.CreateAsync(entity, ct);
        }

        return RedirectToAction(nameof(Scenarios));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("Receivers.View")]
    public async Task<IActionResult> DeleteScenario(int id, CancellationToken ct)
    {
        int networkId = await RequireNetworkIdAsync();
        await _scenarios.DeleteAsync(networkId, id, ct);
        return RedirectToAction(nameof(Scenarios));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("Receivers.View")]
    public async Task<IActionResult> SetDefaultScenario(int id, CancellationToken ct)
    {
        int networkId = await RequireNetworkIdAsync();
        await _scenarios.SetDefaultAsync(networkId, id, ct);
        return RedirectToAction(nameof(Scenarios));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("Receivers.View")]
    public async Task<IActionResult> Start(
        [FromForm] int sectorId,
        [FromForm] int scenarioId,
        [FromForm] int? receiverId,
        [FromForm] double? receiverLat,
        [FromForm] double? receiverLng,
        [FromForm] double? receiverAgl,
        [FromForm] string? receiverName,
        [FromForm] string? receiverIp,
        [FromForm] string? receiverMac,
        CancellationToken ct)
    {
        try
        {
            int networkId = await RequireNetworkIdAsync();
            CalibrationSession session = await CreateSessionAsync(
                networkId, sectorId, scenarioId, receiverId, receiverLat, receiverLng,
                receiverAgl, receiverName, receiverIp, receiverMac, ct);
            return RedirectToAction(nameof(Index), new { code = session.Code });
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [AllowAnonymous]
    [EnableRateLimiting(AbuseProtectionExtensions.SensitiveAuthPolicy)]
    public IActionResult Join(string code, string role = "rx")
    {
        CalibrationSession? session = _sessions.Get(code ?? string.Empty);
        if (session == null)
        {
            return View("~/Views/AntennaCalibration/JoinMissing.cshtml");
        }

        if (CalibrationOptionValues.NormalizeAuth(session.Scenario.AuthMode) == CalibrationOptionValues.AuthLogin
            && !(User.Identity?.IsAuthenticated ?? false))
        {
            return Challenge();
        }

        string normalized = string.Equals(role, "tx", StringComparison.OrdinalIgnoreCase) ? "tx" : "rx";
        if (!session.Scenario.IsDual && normalized == "tx")
        {
            normalized = "rx";
        }

        CalibrationSnapshot snapshot = _sessions.ToSnapshot(session);
        CalibrationJoinViewModel vm = new()
        {
            Code = session.Code,
            Role = normalized,
            IsTransmitter = normalized == "tx",
            Title = normalized == "tx" ? "معايرة المرسل" : "معايرة المستقبل",
            EndpointName = normalized == "tx" ? session.SectorName : session.ReceiverName,
            OtherName = normalized == "tx" ? session.ReceiverName : session.SectorName,
            Scenario = session.Scenario,
            Snapshot = snapshot
        };
        return View("~/Views/AntennaCalibration/Join.cshtml", vm);
    }

    [HttpGet]
    [RequirePermission("Receivers.View")]
    public async Task<IActionResult> ReceiversForSector(int sectorId, CancellationToken ct)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(Array.Empty<object>());
        }

        var rows = await _context.Receivers.AsNoTracking()
            .Where(r => r.SectorId == sectorId && r.NetworkId == networkId.Value && r.IsActive)
            .OrderBy(r => r.Name)
            .Select(r => new
            {
                id = r.Id,
                name = r.Name ?? ("#" + r.Id),
                lat = r.Latitude,
                lng = r.Longitude,
                ip = r.IPAddress,
                agl = r.AntennaHeightAglMeters
            })
            .ToListAsync(ct);
        return Json(rows);
    }

    private async Task<CalibrationIndexViewModel> BuildIndexModelAsync(
        string? code, int? scenarioId, int? sectorId, int? receiverId, CancellationToken ct)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        CalibrationIndexViewModel vm = new()
        {
            PrefillScenarioId = scenarioId,
            PrefillSectorId = sectorId,
            PrefillReceiverId = receiverId
        };
        if (!networkId.HasValue)
        {
            vm.ErrorMessage = "يرجى تحديد شبكة أولاً.";
            return vm;
        }

        vm.Sectors = await _context.Sectors.AsNoTracking()
            .Where(s => s.NetworkId == networkId.Value && s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new CalibrationSectorOption(
                s.Id,
                s.Name ?? ("قطاع #" + s.Id),
                s.Latitude,
                s.Longitude))
            .ToListAsync(ct);
        vm.Scenarios = (await _scenarios.ListAsync(networkId.Value, ct)).ToList();
        vm.RecentSessions = _sessions.ListRecent(networkId.Value).ToList();

        if (!string.IsNullOrWhiteSpace(code))
        {
            CalibrationSession? session = _sessions.Get(code);
            if (session != null && session.NetworkId == networkId.Value)
            {
                vm.Session = _sessions.ToSnapshot(session);
                vm.TransmitterJoinUrl = AbsoluteJoinUrl(session.Code, "tx");
                vm.ReceiverJoinUrl = AbsoluteJoinUrl(session.Code, "rx");
                vm.TransmitterQrDataUri = CalibrationQrCode.PngDataUri(vm.TransmitterJoinUrl);
                vm.ReceiverQrDataUri = CalibrationQrCode.PngDataUri(vm.ReceiverJoinUrl);
            }
            else
            {
                vm.ErrorMessage = "انتهت الجلسة أو الرمز غير تابع لهذه الشبكة.";
            }
        }

        if (TempData["Error"] is string err)
        {
            vm.ErrorMessage = err;
        }

        return vm;
    }

    private string AbsoluteJoinUrl(string code, string role) =>
        $"{Request.Scheme}://{Request.Host}/calibrate/Join?code={Uri.EscapeDataString(code)}&role={Uri.EscapeDataString(role)}";

    private async Task<int> RequireNetworkIdAsync()
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            throw new InvalidOperationException("يرجى تحديد شبكة أولاً.");
        }

        return networkId.Value;
    }

    private async Task<(double Mhz, string Source)> ResolveLosFrequencyAsync(int sectorId, CancellationToken ct)
    {
        int sampleFrequencyMhz = await _context.SectorRadioMetricSamples.AsNoTracking()
            .Where(s => s.SectorId == sectorId && s.FrequencyMhz != null && s.FrequencyMhz > 100)
            .OrderByDescending(s => s.CapturedAt)
            .Select(s => s.FrequencyMhz!.Value)
            .FirstOrDefaultAsync(ct);
        return sampleFrequencyMhz > 100 ? (sampleFrequencyMhz, "sector") : (0, "default");
    }

    private static CalibrationScenarioEditViewModel ToEditVm(CalibrationScenario row) => new()
    {
        Id = row.Id,
        Name = row.Name,
        Description = row.Description,
        IsDefault = row.IsDefault,
        CrewMode = row.CrewMode,
        AimMode = row.AimMode,
        AuthMode = row.AuthMode,
        DisplayMode = row.DisplayMode,
        SuccessMode = row.SuccessMode,
        MinSignalDbm = row.MinSignalDbm,
        PeakHoldSeconds = row.PeakHoldSeconds,
        RequireIpOrMac = row.RequireIpOrMac,
        ShowSnrCcq = row.ShowSnrCcq,
        ShowLosHint = row.ShowLosHint,
        ShowGeometryTargets = row.ShowGeometryTargets,
        SortOrder = row.SortOrder
    };

    private static string? FirstNonEmpty(string? a, string? b)
    {
        if (!string.IsNullOrWhiteSpace(a))
        {
            return a.Trim();
        }

        return string.IsNullOrWhiteSpace(b) ? null : b.Trim();
    }
}
