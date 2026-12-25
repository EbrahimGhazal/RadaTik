using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Helpers;
using RadaTik.Security;
using RadaTik.Services.PricingPreview;
using RadaTik.Services;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PricingPolicies;
using RadaTik.Services.SectorRadio;
using RadaTik.ViewModels.Sector;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace RadaTik.Controllers
{

    public partial class SectorController
    {
        public async Task<IActionResult> RadioEngineering()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            List<Sector> sectors = await _context.Sectors
                .Where(s => s.NetworkId == networkId.Value)
                .Include(s => s.MikroTikServer)
                .AsNoTracking()
                .ToListAsync();

            RadioEngineeringStudyViewModel viewModel = new RadioEngineeringStudyViewModel
            {
                TotalSectors = sectors.Count,
                ActiveSectors = sectors.Count(s => s.IsActive),
                ReadySectors = sectors.Count(s =>
                    s.IsActive &&
                    !string.IsNullOrWhiteSpace(s.IPAddress) &&
                    s.MikroTikServerId > 0 &&
                    s.MikroTikServer != null &&
                    s.MikroTikServer.IsActive),
                MissingIpSectors = sectors.Count(s => string.IsNullOrWhiteSpace(s.IPAddress)),
                MissingServerSectors = sectors.Count(s => s.MikroTikServer == null),
                InactiveServersLinkedSectors = sectors.Count(s => s.MikroTikServer != null && !s.MikroTikServer.IsActive)
            };

            viewModel.ServerProfiles = sectors
                .Where(s => s.MikroTikServer != null)
                .GroupBy(s => DetectServerProfile(s.MikroTikServer!.Name))
                .OrderByDescending(g => g.Count())
                .Select(g => new StudyStatItem
                {
                    Name = g.Key,
                    Count = g.Count(),
                    Note = "توزيع القطاعات حسب عائلة سيرفر MikroTik"
                })
                .ToList();

            viewModel.SectorFamilies = sectors
                .GroupBy(s => DetectSectorFamily(s.Name))
                .OrderByDescending(g => g.Count())
                .Select(g => new StudyStatItem
                {
                    Name = g.Key,
                    Count = g.Count(),
                    Note = "تصنيف تقريبي بالاعتماد على اسم القطاع"
                })
                .ToList();

            viewModel.Scenarios =
            [
                new StudyScenario
                {
                    Name = "سيناريو المراقبة اللحظية",
                    Goal = "عرض تردد/تشويش القطاع كل 1-5 دقائق دون تعديل الإعدادات.",
                    Preconditions = "IP إدارة متاح، ربط القطاع مع سيرفر MikroTik، صلاحية قراءة.",
                    ExecutionFlow = "Job قراءة → Adapter جهازي → حفظ Metrics → تحديث Dashboard + تنبيه.",
                    SuccessKpi = "تغطية قياسات حديثة >= 95% من القطاعات النشطة.",
                    RiskLevel = "منخفض"
                },
                new StudyScenario
                {
                    Name = "سيناريو تغيير التردد المراقَب",
                    Goal = "تنفيذ تغيير التردد بشكل آمن عبر طلب/موافقة/تحقق/Rollback.",
                    Preconditions = "صلاحية RadioControl، تفعيل سجل تدقيق، جاهزية rollback.",
                    ExecutionFlow = "Create Request → Approve → Execute Worker → Verify 60 ثانية → Success أو Rollback.",
                    SuccessKpi = "نسبة نجاح تغييرات مع تحقق نهائي >= 98%.",
                    RiskLevel = "مرتفع"
                },
                new StudyScenario
                {
                    Name = "سيناريو الانقطاع أو ضعف الوصول",
                    Goal = "منع التأثير التشغيلي عند فقدان الوصول لقطاع أو فشل أمر.",
                    Preconditions = "Timeout + Retry + Circuit breaker + Alerting.",
                    ExecutionFlow = "فشل تنفيذ → تسجيل OperationLog → إعادة محاولة محدودة → تنبيه مدير النظام.",
                    SuccessKpi = "اكتشاف الفشل وإخطار الفريق خلال أقل من 2 دقيقة.",
                    RiskLevel = "متوسط"
                }
            ];

            viewModel.Phases =
            [
                new StudyPhase
                {
                    Name = "Phase 0 - Discovery / PoC",
                    TimeEstimate = "5-7 أيام",
                    Tasks =
                    [
                        "تحديد أنواع القطاعات الفعلية وربطها بـ Adapter مناسب.",
                        "تجربة قراءة metrics على عينات 3 أنواع مختلفة.",
                        "توثيق فروقات الأوامر بين الأجهزة/الإصدارات."
                    ],
                    Output = "تقرير توافق + قائمة قدرات مدعومة لكل نوع قطاع."
                },
                new StudyPhase
                {
                    Name = "Phase 1 - Monitoring Only",
                    TimeEstimate = "10-14 يوم",
                    Tasks =
                    [
                        "إنشاء نماذج بيانات SectorRadioMetricSample وواجهات Dashboard.",
                        "تفعيل Polling Jobs دورية مع تنبيهات العتبات.",
                        "اعتماد مؤشرات أداء وتجربة مستخدم متسقة مع هوية النظام."
                    ],
                    Output = "مراقبة دقيقة قابلة للتشغيل دون أي تغيير إعدادات."
                },
                new StudyPhase
                {
                    Name = "Phase 2 - Controlled Radio Control",
                    TimeEstimate = "12-16 يوم",
                    Tasks =
                    [
                        "إنشاء Workflow طلب تغيير التردد + موافقات.",
                        "تنفيذ Worker آمن مع Verify وRollback تلقائي.",
                        "إطلاق صفحة عمليات راديوية وسجل تدقيق مفصل."
                    ],
                    Output = "تحكم مباشر وآمن بإعدادات الراديو مع استدامة تشغيلية."
                }
            ];

            viewModel.RiskControls =
            [
                "منع أي عملية write مباشرة من الواجهة؛ التنفيذ فقط عبر Queue/Worker.",
                "قفل قطاع واحد أثناء التنفيذ (Single sector lock).",
                "Snapshot قبل التعديل وإرجاع تلقائي عند فشل التحقق.",
                "توثيق Audit كامل (المستخدم، الوقت، الإجراء، النتيجة)."
            ];

            viewModel.PerformanceGuidelines =
            [
                "جدولة Polling متدرجة لتقليل الحمل على السيرفرات.",
                "إيقاف Auto-refresh عالي التردد في الصفحات الكبيرة إلا عند الحاجة.",
                "استخدام AsNoTracking في قراءات المراقبة والتحليلات.",
                "تخزين مختصر للـ Raw payload وتطبيق سياسة Retention."
            ];

            ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
            ViewBag.CurrentNetworkId = networkId.Value;
            return View(viewModel);
        }

        // GET: Sector/RadioMonitoring
        [RequirePermission("Sectors.View")]
        public async Task<IActionResult> RadioMonitoring()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            List<Sector> sectors = await _context.Sectors
                .AsNoTracking()
                .Where(s => s.NetworkId == networkId.Value)
                .Include(s => s.MikroTikServer)
                .ToListAsync();

            // Allow manual refresh trigger (PoC).
            if (Request.Query.ContainsKey("refresh"))
            {
                foreach (Sector? s in sectors.Where(x => x.MikroTikServerId > 0))
                {
                    await _sectorRadioQueue.EnqueueAsync(new SectorRadioMetricsJob
                    {
                        SectorId = s.Id,
                        MikroTikServerId = s.MikroTikServerId
                    });
                }
                TempData["Success"] = AppMessages.OperationSuccess;
                return RedirectToAction(nameof(RadioMonitoring));
            }

            List<int> sectorIds = sectors.Select(s => s.Id).ToList();
            List<SectorRadioMetricSample?> latestBySector = await _context.SectorRadioMetricSamples
                .AsNoTracking()
                .Where(x => sectorIds.Contains(x.SectorId))
                .GroupBy(x => x.SectorId)
                .Select(g => g.OrderByDescending(x => x.CapturedAt).FirstOrDefault())
                .ToListAsync();

            Dictionary<int, SectorRadioMetricSample> latestMap = latestBySector
                .Where(x => x != null)
                .ToDictionary(x => x!.SectorId, x => x!);

            List<SectorRadioEvent?> latestAlertsBySector = await _context.SectorRadioEvents
                .AsNoTracking()
                .Where(e => sectorIds.Contains(e.SectorId))
                .GroupBy(e => e.SectorId)
                .Select(g => g.OrderByDescending(x => x.CreatedAt).FirstOrDefault())
                .ToListAsync();

            Dictionary<int, SectorRadioEvent> latestAlertMap = latestAlertsBySector
                .Where(x => x != null)
                .ToDictionary(x => x!.SectorId, x => x!);

            List<SectorRadioMonitoringRow> rows = sectors
                .OrderBy(s => s.Name)
                .Select(s =>
                {
                    latestMap.TryGetValue(s.Id, out SectorRadioMetricSample? sample);
                    return new SectorRadioMonitoringRow
                    {
                        SectorId = s.Id,
                        SectorName = s.Name ?? $"Sector #{s.Id}",
                        SectorIp = s.IPAddress,
                        ServerName = s.MikroTikServer?.Name ?? "—",
                        CapturedAt = sample?.CapturedAt,
                        FrequencyMhz = sample?.FrequencyMhz,
                        NoiseFloorDbm = sample?.NoiseFloorDbm,
                        SignalDbm = sample?.SignalDbm,
                        SnrDb = sample?.SnrDb,
                        CcqPercent = sample?.CcqPercent,
                        LastSeverity = latestAlertMap.TryGetValue(s.Id, out SectorRadioEvent? alert) ? alert.Severity : null,
                        StatusMessage = sample?.StatusMessage ?? "لا توجد قياسات بعد"
                    };
                })
                .ToList();

            DateTime sixHoursAgo = DateTime.Now.AddHours(-6);
            List<SectorRadioMetricSample> trendSamples = await _context.SectorRadioMetricSamples
                .AsNoTracking()
                .Where(x => sectorIds.Contains(x.SectorId) && x.CapturedAt >= sixHoursAgo)
                .OrderBy(x => x.CapturedAt)
                .ToListAsync();

            List<SectorRadioTrendPoint> trendPoints = trendSamples
                .GroupBy(x => new DateTime(
                    x.CapturedAt.Year,
                    x.CapturedAt.Month,
                    x.CapturedAt.Day,
                    x.CapturedAt.Hour,
                    x.CapturedAt.Minute / 20 * 20,
                    0))
                .OrderBy(g => g.Key)
                .Select(g => new SectorRadioTrendPoint
                {
                    BucketAt = g.Key,
                    AvgSnrDb = g.Where(x => x.SnrDb.HasValue).Select(x => (decimal)x.SnrDb!.Value).DefaultIfEmpty().Average(),
                    AvgNoiseDbm = g.Where(x => x.NoiseFloorDbm.HasValue).Select(x => (decimal)x.NoiseFloorDbm!.Value).DefaultIfEmpty().Average(),
                    AvgCcqPercent = g.Where(x => x.CcqPercent.HasValue).Select(x => (decimal)x.CcqPercent!.Value).DefaultIfEmpty().Average()
                })
                .TakeLast(18)
                .ToList();

            List<SectorRadioEventRow> recentEvents = await _context.SectorRadioEvents
                .AsNoTracking()
                .Where(e => sectorIds.Contains(e.SectorId))
                .OrderByDescending(e => e.CreatedAt)
                .Take(20)
                .Join(
                    _context.Sectors.AsNoTracking(),
                    e => e.SectorId,
                    s => s.Id,
                    (e, s) => new SectorRadioEventRow
                    {
                        Id = e.Id,
                        SectorId = e.SectorId,
                        SectorName = s.Name ?? $"Sector #{s.Id}",
                        Severity = e.Severity,
                        MetricName = e.MetricName,
                        MetricValue = e.MetricValue,
                        ThresholdValue = e.ThresholdValue,
                        Message = e.Message,
                        CreatedAt = e.CreatedAt
                    })
                .ToListAsync();

            DateTime freshThreshold = DateTime.Now.AddMinutes(-10);
            SectorRadioMonitoringViewModel viewModel = new SectorRadioMonitoringViewModel
            {
                TotalSectors = sectors.Count,
                Rows = rows,
                MetricsFreshCount = rows.Count(r => r.CapturedAt.HasValue && r.CapturedAt.Value >= freshThreshold),
                StaleCount = rows.Count(r => !r.CapturedAt.HasValue || r.CapturedAt.Value < freshThreshold),
                ActiveAlertsCount = recentEvents.Count(e => e.CreatedAt >= DateTime.Now.AddHours(-24)),
                TrendPoints = trendPoints,
                RecentEvents = recentEvents,
                GeneratedAt = DateTime.Now
            };

            ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
            ViewBag.CurrentNetworkId = networkId.Value;
            return View(viewModel);
        }

        // دالة لحساب IP التالي
        private string GenerateNextIP(string currentIP)
        {
            string[] parts = currentIP.Split('.');

            // تحويل الأجزاء إلى أرقام
            int part0 = int.Parse(parts[0]);
            int part1 = int.Parse(parts[1]);
            int part2 = int.Parse(parts[2]);
            int part3 = int.Parse(parts[3]);

            // زيادة الجزء الأخير
            part3++;

            // إذا تجاوز الجزء الأخير 254، نعيده إلى 10 ونزيد الجزء الثالث
            if (part3 > 254)
            {
                part3 = 10;
                part2++;

                // إذا تجاوز الجزء الثالث 254، نعيده إلى 0 ونزيد الجزء الثاني
                if (part2 > 254)
                {
                    part2 = 0;
                    part1++;

                    // إذا تجاوز الجزء الثاني 254، نعيده إلى 0 ونزيد الجزء الأول
                    if (part1 > 254)
                    {
                        part1 = 0;
                        part0++;

                        // إذا تجاوز الجزء الأول 255، نعيده إلى 10
                        if (part0 > 255)
                        {
                            part0 = 10;
                        }
                    }
                }
            }

            return $"{part0}.{part1}.{part2}.{part3}";
        }

        private sealed record SectorImportPreviewServerJson(
            int serverId,
            string? serverName,
            string? host,
            int totalInterfaces,
            int importable,
            int existing,
            int missingIp,
            bool unsupported,
            string? previewNote,
            decimal unitPrice,
            decimal totalCharge,
            decimal wallet);

        private bool SectorExists(int id)
        {
            return _context.Sectors.Any(e => e.Id == id);
        }

        private static string DetectServerProfile(string? serverName)
        {
            string value = (serverName ?? string.Empty).ToLowerInvariant();
            if (value.Contains("5009"))
            {
                return "MikroTik RB5009";
            }

            if (value.Contains("4011"))
            {
                return "MikroTik RB4011";
            }

            return "MikroTik أخرى";
        }
    }
}
