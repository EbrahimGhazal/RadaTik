using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Domain.FaultDiagnosis;
using RadaTik.Domain.Common;
using RadaTik.Services.ClientPortal;
using RadaTik.Services.Clients;
using RadaTik.Services.Company;
using RadaTik.Services.CustomerService;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PriceOffers;
using RadaTik.Services.Traffic;
using RadaTik.ViewModels.ClientPortal;

namespace RadaTik.Controllers
{
    public partial class ClientPortalController
    {
        [HttpGet]
        public async Task<IActionResult> MyTraffic()
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction(nameof(Index));
            }

            if (!client.IsActive || !client.MikroTikServerId.HasValue || string.IsNullOrWhiteSpace(client.UserName))
            {
                TempData["Error"] = "تعذر تحديد اتصال MikroTik الخاص بحسابك.";
                return RedirectToAction(nameof(Index));
            }

            var server = await _context.MikroTikServers.AsNoTracking()
                .Where(s => s.Id == client.MikroTikServerId.Value && s.IsActive)
                .Select(s => new { s.Id, s.Name, s.Host, s.NetworkId })
                .FirstOrDefaultAsync();

            if (server == null)
            {
                TempData["Error"] = "خادم MikroTik المرتبط بحسابك غير متاح حالياً.";
                return RedirectToAction(nameof(Index));
            }

            ViewBag.ClientName = client.Name ?? client.UserName;
            ViewBag.ClientUserName = client.UserName;
            ViewBag.ServerName = string.IsNullOrWhiteSpace(server.Name) ? "—" : server.Name;
            ViewBag.ServerHost = string.IsNullOrWhiteSpace(server.Host) ? "—" : server.Host;
            ViewBag.FixedServerId = server.Id;
            ViewBag.FixedNetworkId = server.NetworkId;
            ViewBag.ServersJson = System.Text.Json.JsonSerializer.Serialize(new[]
            {
                new
                {
                    id = server.Id,
                    networkId = server.NetworkId,
                    name = server.Name,
                    host = server.Host,
                }
            });
            return View();
        }

        /// <summary>سجل استهلاك التحميل الشهري للمشترك.</summary>
        [HttpGet]
        public async Task<IActionResult> MyUsage(CancellationToken ct)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction(nameof(Index));
            }

            ClientMonthlyDownloadService monthlySvc =
                HttpContext.RequestServices.GetRequiredService<ClientMonthlyDownloadService>();

            if (client.MikroTikServerId.HasValue
                && client.MikroTikServer != null
                && client.MikroTikServer.IsActive
                && !string.IsNullOrWhiteSpace(client.UserName))
            {
                try
                {
                    var readiness = HttpContext.RequestServices
                        .GetRequiredService<ClientPppSessionReadinessService>()
                        .Probe(client.MikroTikServer, client.UserName!);
                    if (readiness.SessionOnline)
                    {
                        await monthlySvc.ApplyRxSampleAsync(client.Id, readiness.RxBytes, ct);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Usage page sample skipped for client {ClientId}", client.Id);
                }
            }

            ClientMonthlyDownloadHistory history = await monthlySvc.GetHistoryAsync(client.Id, maxMonths: 24, ct);
            ClientCurrentMonthDailyUsage dailyUsage = await monthlySvc.GetCurrentMonthDailyAsync(client.Id, ct);
            ClientPortalHomeUsageViewModel daily = ClientPortalHomeUsageViewModel.FromDaily(dailyUsage);
            string dailyChartJson = System.Text.Json.JsonSerializer.Serialize(
                new ClientPortalHomeUsageChartDto
                {
                    Labels = daily.DayLabels,
                    Values = daily.DayValues,
                    Formatted = daily.DayFormatted,
                    Unit = daily.ChartUnit,
                    MonthLabel = daily.MonthLabelAr,
                });

            decimal currentMbps = client.Profile?.DownloadSpeedMbps ?? 0m;
            string currentSpeedDisplay = client.Profile?.DownloadSpeedDisplay
                ?? (string.IsNullOrWhiteSpace(client.ProfileDisplayName) ? "—" : client.ProfileDisplayName);

            List<(decimal Mbps, string Display)> available = [];
            if (client.MikroTikServerId.HasValue)
            {
                int serverId = client.MikroTikServerId.Value;
                int? networkId = client.NetworkId;
                var profileRows = await _context.Profiles.AsNoTracking()
                    .Where(p => p.IsActive && p.IsVisibleToSubscriber && p.MikroTikServerId == serverId)
                    .Where(p => networkId == null || p.NetworkId == null || p.NetworkId == networkId)
                    .Select(p => new { p.Name, p.DownloadSpeed, p.DownloadSpeedUnit })
                    .ToListAsync(ct);
                available = profileRows.Select(p =>
                {
                    var tmp = new Profile
                    {
                        Name = p.Name,
                        DownloadSpeed = p.DownloadSpeed,
                        DownloadSpeedUnit = p.DownloadSpeedUnit,
                    };
                    string label = string.IsNullOrWhiteSpace(tmp.Name)
                        ? tmp.DownloadSpeedDisplay
                        : $"{tmp.DownloadSpeedDisplay} — {tmp.Name}";
                    return (tmp.DownloadSpeedMbps, label);
                }).ToList();
            }

            ClientMonthlyDownloadService.ApplySpeedAdvice(history, currentMbps, currentSpeedDisplay, available);

            return View(new ClientPortalMyUsageViewModel
            {
                ClientName = client.Name ?? client.UserName ?? "مشترك",
                ProfileName = client.Profile?.Name ?? client.ProfileDisplayName ?? "",
                History = history,
                Daily = daily,
                DailyChartJson = dailyChartJson,
            });
        }
    }
}