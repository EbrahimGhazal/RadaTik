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
using RadaTik.ViewModels;
using System.Linq;
using System.Threading.Tasks;
using System.Text.Json;

namespace RadaTik.Controllers
{

    public partial class ReceiverController
    {

        // دالة لحساب IP التالي للمستقبل
        private static string GenerateNextReceiverIP(string? currentIP)
        {
            // حماية من القيم الفارغة أو التنسيق غير الصحيح
            if (string.IsNullOrWhiteSpace(currentIP))
            {
                return "192.168.1.100";
            }

            string[] parts = currentIP.Split('.');
            if (parts.Length != 4)
            {
                return "192.168.1.100";
            }

            // محاولة تحويل الأجزاء إلى أرقام مع fallback آمن
            if (!int.TryParse(parts[0], out int part0) ||
                !int.TryParse(parts[1], out int part1) ||
                !int.TryParse(parts[2], out int part2) ||
                !int.TryParse(parts[3], out int part3))
            {
                return "192.168.1.100";
            }

            // زيادة الجزء الأخير
            part3++;

            // إذا تجاوز الجزء الأخير 254، نعيده إلى 100 ونزيد الجزء الثالث
            if (part3 > 254)
            {
                part3 = 100;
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

                        // إذا تجاوز الجزء الأول 255، نعيده إلى 192
                        if (part0 > 255)
                        {
                            part0 = 192;
                        }
                    }
                }
            }

            return $"{part0}.{part1}.{part2}.{part3}";
        }

        /// <summary>جلب ارتفاع سطح البحر عند نقطة (لتعبئة نموذج المستقبل تلقائياً من الخريطة).</summary>
        [HttpGet]
        [RequirePermission("Receivers.Create")]
        public async Task<IActionResult> GetElevationAtPoint(double lat, double lon, int? sectorId, CancellationToken ct)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (!networkId.HasValue)
            {
                return Json(new { success = false, message = "يرجى تحديد شبكة أولاً" });
            }

            double? elevation = await _lineOfSightAnalysisService.LookupElevationAtAsync(lat, lon, ct);
            if (elevation == null)
            {
                if (sectorId.HasValue && sectorId.Value > 0)
                {
                    double? fallbackSectorElevation = await _context.Sectors
                        .AsNoTracking()
                        .Where(s => s.Id == sectorId.Value && s.NetworkId == networkId.Value)
                        .Select(s => s.ElevationMeters)
                        .FirstOrDefaultAsync(ct);

                    if (fallbackSectorElevation.HasValue)
                    {
                        return Json(new
                        {
                            success = true,
                            elevationMeters = Math.Round(fallbackSectorElevation.Value, 1),
                            isFallback = true
                        });
                    }
                }

                return Json(new { success = false, message = "تعذر جلب الارتفاع من الخدمة الخارجية." });
            }

            return Json(new { success = true, elevationMeters = Math.Round(elevation.Value, 1) });
        }

        /// <summary>تحليل تقريبي لخط الرؤية: تضاريس، فريسنل، مبانٍ وغطاء نباتي من OSM.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("Receivers.Create")]
        public async Task<IActionResult> AnalyzeLineOfSight([FromBody] AnalyzeLineOfSightRequest? request, CancellationToken ct)
        {
            if (request == null || request.SectorId <= 0)
            {
                return Json(new { success = false, message = "بيانات الطلب غير صالحة." });
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                return Json(new { success = false, message = "يرجى تحديد شبكة أولاً" });
            }

            Sector? sector = await _context.Sectors.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == request.SectorId && s.NetworkId == networkId.Value, ct);

            if (sector == null)
            {
                return Json(new { success = false, message = "القطاع غير موجود." });
            }

            (double frequencyMhz, string frequencySource) = await ResolveLosFrequencyAsync(sector.Id, request.FrequencyMhz, ct);

            LineOfSightAnalysisInput input = new LineOfSightAnalysisInput
            {
                SectorLat = sector.Latitude,
                SectorLon = sector.Longitude,
                SectorTerrainElevationMeters = sector.ElevationMeters,
                SectorAntennaAglMeters = sector.AntennaHeightAglMeters ?? 0,
                ReceiverLat = request.ReceiverLatitude,
                ReceiverLon = request.ReceiverLongitude,
                ReceiverTerrainElevationMeters = request.ReceiverElevationMeters,
                ReceiverAntennaAglMeters = request.ReceiverAntennaHeightAglMeters ?? 0,
                SampleCount = 48,
                FrequencyMhz = frequencyMhz,
                FrequencySource = frequencySource
            };

            LineOfSightResult result = await _lineOfSightAnalysisService.AnalyzeAsync(input, ct);

            if (!result.Success)
            {
                return Json(new { success = false, message = result.ErrorMessage ?? "فشل تحليل خط الرؤية." });
            }

            return Json(new { success = true, analysis = result });
        }


        private async Task<(double Mhz, string Source)> ResolveLosFrequencyAsync(
            int sectorId,
            double? requestedMhz,
            CancellationToken ct)
        {
            if (requestedMhz is >= 400 and <= 90_000)
            {
                return (requestedMhz.Value, "user");
            }

            int sampleFrequencyMhz = await _context.SectorRadioMetricSamples.AsNoTracking()
                .Where(s => s.SectorId == sectorId && s.FrequencyMhz != null && s.FrequencyMhz > 100)
                .OrderByDescending(s => s.CapturedAt)
                .Select(s => s.FrequencyMhz!.Value)
                .FirstOrDefaultAsync(ct);

            if (sampleFrequencyMhz > 100)
            {
                return (sampleFrequencyMhz, "sector");
            }

            return (0, "default");
        }

        private static bool IsValidLatLng(double lat, double lon) =>
            lat is >= -90 and <= 90 && lon is >= -180 and <= 180;

        // API: الحصول على معلومات القطاع المحدد (للخريطة)
        [HttpGet]
        [RequirePermission("Receivers.View")]
        public async Task<IActionResult> GetSectorInfo(int sectorId)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    return Json(new { success = false, message = "يرجى تحديد شبكة أولاً" });
                }

                IList<string> userRoles = user != null
                    ? await _userManager.GetRolesAsync(user)
                    : Array.Empty<string>();
                bool isCompanyAdmin = userRoles.Contains(RoleNames.NetworkAdministrator);
                IReadOnlyCollection<int> sectorScope = await ResolveReceiverSectorScopeAsync(networkId.Value, isCompanyAdmin);

                Sector? sector = await _context.Sectors
                    .Where(s => s.NetworkId.HasValue && sectorScope.Contains(s.NetworkId.Value))
                    .Include(s => s.MikroTikServer)
                    .Include(s => s.Receivers)
                    .FirstOrDefaultAsync(s => s.Id == sectorId);

                if (sector == null)
                {
                    return Json(new { success = false, message = "القطاع غير موجود" });
                }

                List<ReceiverMapPointJson> receivers = sector.Receivers
                    .Select(r => new ReceiverMapPointJson(r.Id, r.Name, r.Latitude, r.Longitude, r.IPAddress))
                    .ToList();

                int? sectorFrequencyMhz = await _context.SectorRadioMetricSamples.AsNoTracking()
                    .Where(s => s.SectorId == sector.Id && s.FrequencyMhz != null && s.FrequencyMhz > 100)
                    .OrderByDescending(s => s.CapturedAt)
                    .Select(s => s.FrequencyMhz)
                    .FirstOrDefaultAsync();

                return Json(new
                {
                    success = true,
                    sector = new
                    {
                        id = sector.Id,
                        name = sector.Name,
                        latitude = sector.Latitude,
                        longitude = sector.Longitude,
                        direction = sector.Direction,
                        coverageAngle = sector.CoverageAngle,
                        coverageRange = sector.CoverageRange,
                        ipAddress = sector.IPAddress,
                        networkMask = sector.NetworkMask,
                        elevationMeters = sector.ElevationMeters,
                        antennaHeightAglMeters = sector.AntennaHeightAglMeters,
                        frequencyMhz = sectorFrequencyMhz
                    },
                    receivers = receivers
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        private sealed record ReceiverMapPointJson(int id, string? name, double latitude, double longitude, string? ip);

        private sealed record ReceiverMapSectorSummaryJson(
            int id,
            string? name,
            double latitude,
            double longitude,
            double direction,
            double coverageAngle,
            double coverageRange,
            IEnumerable<ReceiverMapPointJson> receivers);

        private sealed record ReceiverCreateMapSectorJson(
            int id,
            string? name,
            int mikrotikServerId,
            double latitude,
            double longitude,
            double direction,
            double coverageAngle,
            double coverageRange,
            string? ipAddress,
            string? networkMask,
            double? elevationMeters,
            double? antennaHeightAglMeters,
            IEnumerable<ReceiverMapPointJson> receivers);

        private bool ReceiverExists(int id)
        {
            return _context.Receivers.Any(e => e.Id == id);
        }

        private async Task<HashSet<int>> GetPendingReceiverIdsAsync(int selectedNetworkId)
        {
            Network? selectedNetwork = await _context.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == selectedNetworkId);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId;

            List<string> notes = await _context.NetworkServiceRequests
                .AsNoTracking()
                .Where(r =>
                    r.NetworkId == companyNetworkId &&
                    r.Status == NetworkServiceRequestStatus.Pending &&
                    r.FeatureKey == FeatureKeys.Receivers &&
                    r.Notes != null &&
                    r.Notes.StartsWith("EMP_REQ:RECEIVER_"))
                .Select(r => r.Notes!)
                .ToListAsync();

            HashSet<int> ids = new HashSet<int>();
            foreach (string note in notes)
            {
                if (EmployeeApprovalRequestHelper.TryParse(note, out EmployeeApprovalRequestKind kind, out int entityId, out _) &&
                    (kind == EmployeeApprovalRequestKind.ReceiverCreate || kind == EmployeeApprovalRequestKind.ReceiverEdit))
                {
                    ids.Add(entityId);
                }
            }

            return ids;
        }

        private async Task CreateEmployeeApprovalRequestAsync(
            int selectedNetworkId,
            string actorUserId,
            string featureKey,
            string notes,
            decimal expectedChargeAmountSyp = 0m)
        {
            Network? selectedNetwork = await _context.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == selectedNetworkId);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId;

            NetworkServiceRequest request = new NetworkServiceRequest
            {
                NetworkId = companyNetworkId,
                FeatureKey = featureKey,
                BillingPeriod = PricingBillingPeriod.OneTime,
                AmountSYP = Math.Max(0m, WalletMath.CeilSyp(expectedChargeAmountSyp)),
                AmountUSD = 0m,
                Currency = PricingCurrency.SYP_New,
                Status = NetworkServiceRequestStatus.Pending,
                RequestedByUserId = actorUserId,
                RequestedAt = DateTime.Now,
                Notes = notes
            };
            _context.NetworkServiceRequests.Add(request);
            await _context.SaveChangesAsync();

            await CreateManagerApprovalNotificationsAsync(companyNetworkId, actorUserId, featureKey, request.Id);
        }
    }
}
