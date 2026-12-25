namespace RadaTik.Helpers;

/// <summary>
/// تجميع تغطية عامة حسب المحافظات دون كشف مواقع الأبراج/القطاعات.
/// </summary>
public static class PublicCoverageRegions
{
    public sealed record RegionDef(string Key, string Name, double Lat, double Lng);

    /// <summary>مراكز تقريبية لمحافظات سوريا — للعرض المناطقي فقط.</summary>
    public static readonly IReadOnlyList<RegionDef> SyriaRegions =
    [
        new("damascus", "دمشق", 33.5138, 36.2765),
        new("rif-dimashq", "ريف دمشق", 33.5167, 36.9500),
        new("aleppo", "حلب", 36.2021, 37.1343),
        new("homs", "حمص", 34.7268, 36.7234),
        new("hama", "حماة", 35.1318, 36.7578),
        new("latakia", "اللاذقية", 35.5317, 35.7906),
        new("tartus", "طرطوس", 34.8890, 35.8866),
        new("idlib", "إدلب", 35.9306, 36.6339),
        new("deir-ez-zor", "دير الزور", 35.3333, 40.1500),
        new("raqqa", "الرقة", 35.9500, 39.0167),
        new("hasakah", "الحسكة", 36.5000, 40.7500),
        new("daraa", "درعا", 32.6189, 36.1021),
        new("suwayda", "السويداء", 32.7089, 36.5694),
        new("quneitra", "القنيطرة", 33.1253, 35.8240),
    ];

    public static RegionDef? ResolveNearest(double latitude, double longitude)
    {
        RegionDef? best = null;
        double bestDist = double.MaxValue;
        foreach (RegionDef region in SyriaRegions)
        {
            double dLat = region.Lat - latitude;
            double dLng = region.Lng - longitude;
            double dist = (dLat * dLat) + (dLng * dLng);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = region;
            }
        }

        // تجاهل نقاط بعيدة جداً عن سوريا (~2.5 درجة ≈ 250كم)
        return bestDist <= 6.25 ? best : null;
    }

    public static IEnumerable<string> ParseDeclaredGovernorates(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            yield break;
        }

        char[] separators = [',', '،', ';', '؛', '/', '|', '\n', '\r', '\t'];
        foreach (string part in raw.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!string.IsNullOrWhiteSpace(part))
            {
                yield return part;
            }
        }
    }

    public static RegionDef? MatchByName(string name)
    {
        string normalized = Normalize(name);
        foreach (RegionDef region in SyriaRegions)
        {
            if (Normalize(region.Name) == normalized ||
                normalized.Contains(Normalize(region.Name), StringComparison.Ordinal) ||
                Normalize(region.Name).Contains(normalized, StringComparison.Ordinal))
            {
                return region;
            }
        }

        return null;
    }

    private static string Normalize(string value) =>
        value.Trim()
            .Replace("محافظة", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" ", "", StringComparison.Ordinal)
            .Replace("أ", "ا", StringComparison.Ordinal)
            .Replace("إ", "ا", StringComparison.Ordinal)
            .Replace("آ", "ا", StringComparison.Ordinal)
            .Replace("ة", "ه", StringComparison.Ordinal);
}
