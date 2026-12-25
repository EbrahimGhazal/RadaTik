using System.Globalization;

namespace RadaTik.Services.Clients;

/// <summary>
/// ترتيب نقاط التحصيل حسب القرب من موقع المشترك.
/// </summary>
public static class CollectionPointProximity
{
    public static bool IsUsableCoordinate(double? latitude, double? longitude)
    {
        if (!latitude.HasValue || !longitude.HasValue)
        {
            return false;
        }

        double lat = latitude.Value;
        double lng = longitude.Value;
        if (double.IsNaN(lat) || double.IsNaN(lng) || double.IsInfinity(lat) || double.IsInfinity(lng))
        {
            return false;
        }

        // (0,0) غالباً قيمة فارغة وليست موقعاً حقيقياً في نطاق التشغيل.
        if (Math.Abs(lat) < 0.000001 && Math.Abs(lng) < 0.000001)
        {
            return false;
        }

        return lat is >= -90 and <= 90 && lng is >= -180 and <= 180;
    }

    public static double? DistanceMeters(
        double? originLatitude,
        double? originLongitude,
        double? pointLatitude,
        double? pointLongitude)
    {
        if (!IsUsableCoordinate(originLatitude, originLongitude)
            || !IsUsableCoordinate(pointLatitude, pointLongitude))
        {
            return null;
        }

        return LineOfSightMath.HaversineMeters(
            originLatitude!.Value,
            originLongitude!.Value,
            pointLatitude!.Value,
            pointLongitude!.Value);
    }

    public static string FormatDistanceLabel(double? distanceMeters)
    {
        if (!distanceMeters.HasValue || distanceMeters.Value < 0)
        {
            return string.Empty;
        }

        if (distanceMeters.Value < 1000)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                " (~{0:0} م)",
                Math.Round(distanceMeters.Value));
        }

        return string.Format(
            CultureInfo.InvariantCulture,
            " (~{0:0.##} كم)",
            distanceMeters.Value / 1000.0);
    }

    public static IReadOnlyList<T> OrderNearestFirst<T>(
        IEnumerable<T> items,
        Func<T, double?> getDistanceMeters,
        Func<T, string> getDisplayName)
    {
        return items
            .OrderBy(item => getDistanceMeters(item).HasValue ? 0 : 1)
            .ThenBy(item => getDistanceMeters(item) ?? double.MaxValue)
            .ThenBy(item => getDisplayName(item), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
