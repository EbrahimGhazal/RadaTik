using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.Services.Clients;
using global::RadaTik.Services.Dashboard;
using RadaTik.Areas.CompanyAdmin.ViewModels;
using RadaTik.Domain.Dashboard;
using global::RadaTik.ViewModels.UI;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class DashboardController
{
    /// <summary>
    /// بيانات المخططات والخريطة للوحة التحكم — شبكة مدير الشركة الحالية (JSON).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> InsightsData()
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null || !user.NetworkId.HasValue)
        {
            return Json(new { error = "network_required" });
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { error = "network_required" });
        }

        int nid = networkId.Value;
        DateTime today = DateTime.Now;
        DateTime monthEnd = new DateTime(today.Year, today.Month, 1);
        DateTime monthStart = monthEnd.AddMonths(-11);
        DateTime fromDay = today.Date.AddDays(-29);

        List<DateTime> signupDates = await _context.Clients
            .AsNoTracking()
            .Where(c => c.NetworkId == nid && c.CreatedDate >= monthStart)
            .Select(c => c.CreatedDate)
            .ToListAsync();

        int monthSpan = ((monthEnd.Year - monthStart.Year) * 12) + (monthEnd.Month - monthStart.Month) + 1;
        List<object> monthly = [.. Enumerable.Range(0, monthSpan).Select(i =>
        {
            DateTime d = monthStart.AddMonths(i);
            DateTime next = d.AddMonths(1);
            int users = signupDates.Count(x => x >= d && x < next);
            return (object)new
            {
                M = d.ToString("yyyy/MM", CultureInfo.InvariantCulture),
                Users = users
            };
        })];

        int dailyCount = (today.Date - fromDay).Days + 1;
        List<object> daily = [.. Enumerable.Range(0, dailyCount).Select(i =>
        {
            DateTime day = fromDay.AddDays(i);
            DateTime next = day.AddDays(1);
            int count = signupDates.Count(x => x >= day && x < next);
            return (object)new
            {
                T = day.ToString("dd/MM", CultureInfo.InvariantCulture),
                Count = count
            };
        })];

        List<InsightsReceiverRawRow> receiversRaw = await _context.Receivers
            .AsNoTracking()
            .Where(r => r.NetworkId == nid)
            .OrderBy(r => r.Name)
            .Select(r => new InsightsReceiverRawRow(
                r.Id,
                r.Name ?? "",
                r.Latitude,
                r.Longitude,
                _context.Clients.Count(c => c.ReceiverId == r.Id && c.NetworkId == nid),
                r.Sector != null ? r.Sector.Name ?? "" : "",
                r.IPAddress,
                r.IsActive))
            .ToListAsync();

        List<InsightsReceiverOutRow> receivers = receiversRaw
            .Where(r => HasMapCoordinate(r.Latitude, r.Longitude))
            .Select(r => new InsightsReceiverOutRow(
                r.Id,
                r.Name,
                r.Latitude,
                r.Longitude,
                r.Clients,
                r.SectorName,
                r.IpAddress,
                r.IsActive,
                Url.RouteUrl("networkManager-receiver", new { action = "Details", id = r.Id }) ?? string.Empty))
            .ToList();

        List<InsightsSectorRawRow> sectorsRaw = await _context.Sectors
            .AsNoTracking()
            .Where(s => s.NetworkId == nid)
            .OrderBy(s => s.Name)
            .Select(s => new InsightsSectorRawRow(
                s.Id,
                s.Name ?? "",
                s.Latitude,
                s.Longitude,
                s.Direction,
                s.CoverageAngle,
                s.CoverageRange,
                _context.Receivers.Count(r => r.SectorId == s.Id && r.NetworkId == nid),
                _context.Clients.Count(c =>
                    c.NetworkId == nid && c.IsActive && c.Receiver != null && c.Receiver.SectorId == s.Id),
                _context.Clients
                    .Where(c => c.NetworkId == nid && c.IsActive && c.Receiver != null && c.Receiver.SectorId == s.Id)
                    .Sum(c => c.Profile == null ? 0m : c.Profile.Price * (1 + c.Profile.VATPercentage / 100m)),
                s.IPAddress,
                s.IsActive))
            .ToListAsync();

        List<InsightsSectorOutRow> sectors = sectorsRaw
            .Where(s => HasMapCoordinate(s.Lat, s.Lng))
            .Select(s => new InsightsSectorOutRow(
                s.Id,
                s.Name,
                s.Lat,
                s.Lng,
                s.Direction,
                s.CoverageAngle,
                s.CoverageRange,
                s.ReceiverCount,
                s.SubscriberCount,
                s.PackagesTotal,
                s.IpAddress,
                s.IsActive,
                Url.RouteUrl("networkManager-sector", new { action = "Details", id = s.Id }) ?? string.Empty))
            .ToList();

        List<InsightsActivityRow> activity = await _context.Clients
            .AsNoTracking()
            .Where(c => c.NetworkId == nid)
            .OrderByDescending(c => c.CreatedDate)
            .Take(8)
            .Select(c => new InsightsActivityRow(
                c.Id,
                (c.Name ?? c.UserName ?? "عميل") + (c.IsActive ? "" : " (غير نشط)"),
                c.CreatedDate))
            .ToListAsync();

        return Json(new
        {
            monthlySignups = monthly,
            dailySignups = daily,
            receivers,
            sectors,
            activity
        });
    }

    private static bool HasMapCoordinate(double latitude, double longitude) =>
        latitude is >= -90 and <= 90
        && longitude is >= -180 and <= 180
        && !(Math.Abs(latitude) < 0.0001 && Math.Abs(longitude) < 0.0001);

    /// <summary>
    /// مخططات الاتصال الحي: إجمالي/متصل/غير متصل وعلى مستوى كل سيرفر.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> LiveConnectionInsights(CancellationToken ct = default)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null || !user.NetworkId.HasValue)
        {
            return Json(new { error = "network_required" });
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { error = "network_required" });
        }

        try
        {
            DashboardLiveConnectionInsights insights = await _liveConnectionInsights.GetAsync(networkId.Value, ct);
            return LiveConnectionJson(insights);
        }
        catch (Exception)
        {
            return Json(new
            {
                ready = false,
                total = 0,
                connected = 0,
                disconnected = 0,
                inactive = 0,
                offlineOver1Day = 0,
                offlineOver2Days = 0,
                offlineOver3Days = 0,
                offlineUnknownDuration = 0,
                servers = Array.Empty<object>(),
                error = "unavailable"
            });
        }
    }

    /// <summary>
    /// قراءة جلسات /ppp/active من سيرفر واحد ثم إعادة حساب أرقام البطاقة من النتيجة.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RefreshServerLiveConnection(int serverId, CancellationToken ct = default)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null || !user.NetworkId.HasValue)
        {
            return Json(new { error = "network_required" });
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { error = "network_required" });
        }

        try
        {
            ServerLiveRefreshResult result = await _liveConnectionRefresh.RefreshServerAsync(networkId.Value, serverId, ct);
            if (result.Status == ServerLiveRefreshStatus.NotFound)
            {
                return Json(new { error = "server_not_found", refreshedServerId = serverId });
            }

            DashboardLiveConnectionInsights insights = await _liveConnectionInsights.GetAsync(networkId.Value, ct);
            string? error = result.Status switch
            {
                ServerLiveRefreshStatus.Busy => "refresh_busy",
                ServerLiveRefreshStatus.Unreachable => "server_unreachable",
                _ => null
            };
            return LiveConnectionJson(insights, serverId, result.Status.ToString(), error);
        }
        catch (Exception)
        {
            return Json(new { error = "unavailable", refreshedServerId = serverId });
        }
    }

    private JsonResult LiveConnectionJson(
        DashboardLiveConnectionInsights insights,
        int? refreshedServerId = null,
        string? refreshStatus = null,
        string? error = null) =>
        Json(new
        {
            ready = insights.Ready,
            capturedAt = insights.CapturedAt,
            total = insights.TotalClients,
            connected = insights.ConnectedClients,
            disconnected = insights.DisconnectedClients,
            inactive = insights.InactiveClients,
            offlineOver1Day = insights.OfflineOver1Day,
            offlineOver2Days = insights.OfflineOver2Days,
            offlineOver3Days = insights.OfflineOver3Days,
            offlineUnknownDuration = insights.OfflineUnknownDuration,
            refreshedServerId,
            refreshStatus,
            error,
            servers = insights.Servers.Select(s => new
            {
                id = s.ServerId,
                name = s.ServerName,
                total = s.TotalClients,
                connected = s.ConnectedClients,
                disconnected = s.DisconnectedClients,
                inactive = s.InactiveClients,
                reachable = s.Reachable,
                capturedAt = s.CapturedAt
            })
        });
}
