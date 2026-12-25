using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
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

public partial class AntennaCalibrationController
{

    private async Task<CalibrationSession> CreateSessionAsync(
        int networkId,
        int sectorId,
        int scenarioId,
        int? receiverId,
        double? receiverLat,
        double? receiverLng,
        double? receiverAgl,
        string? receiverName,
        string? receiverIp,
        string? receiverMac,
        CancellationToken ct)
    {
        CalibrationScenario scenarioEntity = await _scenarios.GetAsync(networkId, scenarioId, ct)
            ?? throw new InvalidOperationException("اختر سيناريو معايرة.");
        CalibrationScenarioSnapshot scenario = CalibrationScenarioSnapshot.FromEntity(scenarioEntity);

        Sector? sector = await _context.Sectors.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == sectorId && s.NetworkId == networkId, ct)
            ?? throw new InvalidOperationException("القطاع غير موجود في الشبكة الحالية.");

        Receiver? receiver = null;
        if (receiverId is > 0)
        {
            receiver = await _context.Receivers.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == receiverId.Value && r.SectorId == sectorId && r.NetworkId == networkId, ct)
                ?? throw new InvalidOperationException("المستقبل غير موجود في هذا القطاع.");
        }

        double lat = receiver?.Latitude ?? receiverLat ?? double.NaN;
        double lng = receiver?.Longitude ?? receiverLng ?? double.NaN;
        if (lat is < -90 or > 90 || lng is < -180 or > 180 || double.IsNaN(lat) || double.IsNaN(lng))
        {
            throw new InvalidOperationException("حدد مستقبلاً محفوظاً أو انقر نقطة على الخريطة.");
        }

        string? ip = FirstNonEmpty(receiverIp, receiver?.IPAddress);
        string? mac = string.IsNullOrWhiteSpace(receiverMac) ? null : receiverMac.Trim();
        if (scenario.RequireIpOrMac && scenario.NeedsRadio && string.IsNullOrWhiteSpace(ip) && string.IsNullOrWhiteSpace(mac))
        {
            throw new InvalidOperationException("هذا السيناريو يتطلب IP أو MAC للمستقبل لربط الإشارة.");
        }

        double sectorAgl = sector.AntennaHeightAglMeters is > 0 ? sector.AntennaHeightAglMeters.Value : 12;
        double rxAgl = receiver?.AntennaHeightAglMeters is > 0
            ? receiver.AntennaHeightAglMeters.Value
            : (receiverAgl is > 0 ? receiverAgl.Value : 6);
        double? sectorTerrain = sector.ElevationMeters
            ?? await _lineOfSight.LookupElevationAtAsync(sector.Latitude, sector.Longitude, ct);
        double? receiverTerrain = receiver?.ElevationMeters
            ?? await _lineOfSight.LookupElevationAtAsync(lat, lng, ct);
        if (sectorTerrain == null || receiverTerrain == null)
        {
            throw new InvalidOperationException("تعذر تحديد ارتفاع الأرض للطرفين.");
        }

        AntennaAlignmentResult alignment = LineOfSightMath.ComputeAlignment(
            sector.Latitude, sector.Longitude, sectorTerrain.Value + sectorAgl,
            sector.Direction, sector.CoverageAngle,
            lat, lng, receiverTerrain.Value + rxAgl);

        if (alignment.DistanceMeters < 5)
        {
            throw new InvalidOperationException("المسافة بين الطرفين شبه معدومة.");
        }

        string pathSummary = "تعذر تحليل خط الرؤية. المعايرة الهندسية ما زالت صالحة.";
        bool pathClear = true;
        if (scenario.ShowLosHint)
        {
            try
            {
                (double frequencyMhz, string frequencySource) = await ResolveLosFrequencyAsync(sector.Id, ct);
                LineOfSightResult los = await _lineOfSight.AnalyzeAsync(new LineOfSightAnalysisInput
                {
                    SectorLat = sector.Latitude,
                    SectorLon = sector.Longitude,
                    SectorTerrainElevationMeters = sectorTerrain,
                    SectorAntennaAglMeters = sectorAgl,
                    ReceiverLat = lat,
                    ReceiverLon = lng,
                    ReceiverTerrainElevationMeters = receiverTerrain,
                    ReceiverAntennaAglMeters = rxAgl,
                    FrequencyMhz = frequencyMhz,
                    FrequencySource = frequencySource
                }, ct);
                if (los.Success)
                {
                    pathClear = los.PathClear;
                    pathSummary = los.PathClear
                        ? "المسار مفتوح تقريباً. اضبط حتى أعلى إشارة ثم اربط."
                        : (los.TerrainNote ?? "عائق محتمل على المسار. راقب الإشارة بعد المحاذاة.");
                    if (!los.TerrainClear)
                    {
                        pathSummary = "التضاريس تقطع الخط. توجيه الهوائي لن يفتح المسار.";
                    }
                    else if (!los.FresnelClear)
                    {
                        pathSummary = "منطقة فريسنل غير خالية. قد تضعف الإشارة حتى مع محاذاة صحيحة.";
                    }
                }
                else if (!string.IsNullOrWhiteSpace(los.ErrorMessage))
                {
                    pathSummary = los.ErrorMessage;
                }
            }
            catch
            {
                // keep default path summary
            }
        }

        string name = receiver?.Name
            ?? (string.IsNullOrWhiteSpace(receiverName) ? "نقطة ميدانية" : receiverName.Trim());
        CalibrationSession session = new()
        {
            Code = CalibrationSessionStore.NewCode(),
            NetworkId = networkId,
            SectorId = sector.Id,
            ReceiverId = receiver?.Id,
            SectorName = sector.Name ?? "المرسل",
            ReceiverName = name,
            ReceiverLatitude = lat,
            ReceiverLongitude = lng,
            ReceiverIp = ip,
            ReceiverMac = mac,
            Alignment = alignment,
            SectorAntennaMsl = sectorTerrain.Value + sectorAgl,
            ReceiverAntennaMsl = receiverTerrain.Value + rxAgl,
            PathSummary = pathSummary,
            PathClear = pathClear,
            Scenario = scenario
        };
        return _sessions.Create(session);
    }
}
