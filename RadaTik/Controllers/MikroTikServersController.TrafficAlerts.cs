using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Traffic;
using RadaTik.ViewModels.MikroTikServers;

namespace RadaTik.Controllers;

public partial class MikroTikServersController
{
    // GET: MikroTikServers/TrafficAlerts
    [HttpGet]
    [RequirePermission("MikroTikServers.View")]
    public async Task<IActionResult> TrafficAlerts(CancellationToken cancellationToken)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (user is null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network");
        }

        List<MikroTikServer> servers = await _context.MikroTikServers
            .AsNoTracking()
            .Where(s => s.NetworkId == networkId.Value)
            .OrderByDescending(s => s.IsActive)
            .ThenBy(s => s.Name)
            .ToListAsync(cancellationToken);

        Dictionary<int, (int Total, int Enabled)> ifaceStats = await _context.MikroTikInterfaceCatalogEntries
            .AsNoTracking()
            .Where(e => e.NetworkId == networkId.Value)
            .GroupBy(e => e.MikroTikServerId)
            .Select(g => new
            {
                ServerId = g.Key,
                Total = g.Count(),
                Enabled = g.Count(e => e.TrafficAlertEnabled)
            })
            .ToDictionaryAsync(
                x => x.ServerId,
                x => (x.Total, x.Enabled),
                cancellationToken);

        TrafficAlertThresholdPolicy policy = HttpContext.RequestServices
            .GetRequiredService<TrafficAlertThresholdPolicy>();
        (double defaultRx, double defaultTx) = policy.PlatformDefaultsMbps;

        List<TrafficAlertServerListItemViewModel> model = servers.Select(s =>
        {
            ifaceStats.TryGetValue(s.Id, out (int Total, int Enabled) stats);
            return new TrafficAlertServerListItemViewModel
            {
                ServerId = s.Id,
                ServerName = s.Name,
                Host = s.Host,
                IsActive = s.IsActive,
                ServerAlertEnabled = s.TrafficAlertEnabled,
                ServerRxWarnMbps = s.TrafficAlertRxWarnMbps,
                ServerTxWarnMbps = s.TrafficAlertTxWarnMbps,
                InterfaceCount = stats.Total,
                EnabledInterfaceAlerts = stats.Enabled
            };
        }).ToList();

        ViewBag.DefaultRxWarnMbps = defaultRx;
        ViewBag.DefaultTxWarnMbps = defaultTx;
        return View(model);
    }

    // GET: MikroTikServers/TrafficAlertSettings/5
    [HttpGet]
    [RequirePermission("MikroTikServers.Edit")]
    public async Task<IActionResult> TrafficAlertSettings(int? id, CancellationToken cancellationToken)
    {
        if (id is null)
        {
            return RedirectToAction(nameof(TrafficAlerts));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (user is null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network");
        }

        TrafficAlertSettingsViewModel? model = await _trafficAlertSettings.GetAsync(
            id.Value, networkId.Value, cancellationToken);

        if (model is null)
        {
            return NotFound();
        }

        return View(model);
    }

    // POST: MikroTikServers/TrafficAlertSettings/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("MikroTikServers.Edit")]
    public async Task<IActionResult> TrafficAlertSettings(
        int id,
        TrafficAlertSettingsViewModel model,
        CancellationToken cancellationToken)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (user is null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network");
        }

        if (model is null || id != model.ServerId)
        {
            return BadRequest();
        }

        if (!ModelState.IsValid)
        {
            TrafficAlertSettingsViewModel? fresh = await _trafficAlertSettings.GetAsync(
                id, networkId.Value, cancellationToken);
            if (fresh is null)
            {
                return NotFound();
            }

            // Preserve posted values on redisplay.
            fresh.ServerAlertEnabled = model.ServerAlertEnabled;
            fresh.ServerRxWarnMbps = model.ServerRxWarnMbps;
            fresh.ServerTxWarnMbps = model.ServerTxWarnMbps;
            MergePostedInterfaceRows(fresh, model);
            return View(fresh);
        }

        TrafficAlertSettingsSaveResult result = await _trafficAlertSettings.SaveAsync(
            model, networkId.Value, cancellationToken);

        if (!result.Succeeded)
        {
            TempData["Error"] = result.ErrorMessage ?? "تعذر حفظ إعدادات تنبيه الترافك.";
            TrafficAlertSettingsViewModel? reload = await _trafficAlertSettings.GetAsync(
                id, networkId.Value, cancellationToken);
            return reload is null ? NotFound() : View(reload);
        }

        TempData["Success"] = "تم حفظ عتبات تنبيه الترافك بنجاح.";
        return RedirectToAction(nameof(TrafficAlertSettings), new { id });
    }

    private static void MergePostedInterfaceRows(
        TrafficAlertSettingsViewModel target,
        TrafficAlertSettingsViewModel posted)
    {
        Dictionary<long, InterfaceTrafficAlertRowViewModel> postedById =
            (posted.Interfaces ?? new List<InterfaceTrafficAlertRowViewModel>())
            .ToDictionary(r => r.CatalogEntryId);

        foreach (InterfaceTrafficAlertRowViewModel row in target.Interfaces)
        {
            if (!postedById.TryGetValue(row.CatalogEntryId, out InterfaceTrafficAlertRowViewModel? p))
            {
                continue;
            }

            row.AlertEnabled = p.AlertEnabled;
            row.RxWarnMbps = p.RxWarnMbps;
            row.TxWarnMbps = p.TxWarnMbps;
        }
    }
}
