using System.Globalization;
using System.Text.RegularExpressions;
using RadaTik.Models;

namespace RadaTik.Domain.Dashboard;

public sealed record PlanUsageSlice(string? PlanName, int? SectorId, string? SectorName, bool IsActive, int Count);

public sealed record PlanUsageProfile(
    string Name,
    int DownloadSpeed,
    SpeedUnit DownloadUnit,
    int? UploadSpeed,
    SpeedUnit? UploadUnit,
    decimal Price,
    BillingCycle BillingCycle,
    bool IsActive);

public sealed record PlanUsageTower(int? SectorId, string Name, int Subscribers, int ActiveSubscribers);

public sealed record PlanUsageNode(
    string Key,
    string Name,
    int Subscribers,
    int ActiveSubscribers,
    decimal PercentOfTotal,
    string SpeedLabel,
    decimal SpeedMbps,
    string PriceLabel,
    string BillingLabel,
    int MergedProfileCount,
    IReadOnlyList<PlanUsageTower> Towers);

public sealed record PlanUsageFlow(int TotalSubscribers, decimal TotalSpeedMbps, IReadOnlyList<PlanUsageNode> Nodes);

public static class PlanUsageFlowBuilder
{
    public const string UnassignedPlanName = "بدون باقة";
    public const string UnassignedTowerName = "بدون برج";

    public static PlanUsageFlow Build(
        int totalSubscribers,
        IEnumerable<PlanUsageSlice> slices,
        IEnumerable<PlanUsageProfile> profiles)
    {
        List<PlanUsageSlice> sliceList = slices.Where(s => s.Count > 0).ToList();
        Dictionary<string, List<PlanUsageProfile>> profilesByName = profiles
            .GroupBy(p => Normalize(p.Name), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        List<PlanUsageNode> nodes = sliceList
            .GroupBy(s => Normalize(s.PlanName), StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                string key = group.Key;
                string display = string.IsNullOrEmpty(key)
                    ? UnassignedPlanName
                    : PreferredName(group, profilesByName);
                int subscribers = group.Sum(s => s.Count);
                int active = group.Where(s => s.IsActive).Sum(s => s.Count);
                profilesByName.TryGetValue(key, out List<PlanUsageProfile>? related);
                related ??= [];
                return new PlanUsageNode(
                    key,
                    display,
                    subscribers,
                    active,
                    Percent(subscribers, totalSubscribers),
                    SpeedLabel(related),
                    SpeedMbps(related, display),
                    PriceLabel(related),
                    BillingLabel(related),
                    related.Count,
                    Towers(group));
            })
            .OrderByDescending(n => n.Subscribers)
            .ThenBy(n => n.Name, StringComparer.CurrentCulture)
            .ToList();

        decimal totalSpeedMbps = nodes.Sum(n => n.SpeedMbps * n.Subscribers);
        return new PlanUsageFlow(totalSubscribers, totalSpeedMbps, nodes);
    }

    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        return string.Join(' ', name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string PreferredName(
        IGrouping<string, PlanUsageSlice> group,
        Dictionary<string, List<PlanUsageProfile>> profilesByName)
    {
        string? fromSlice = group
            .Select(s => s.PlanName?.Trim())
            .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
        if (profilesByName.TryGetValue(group.Key, out List<PlanUsageProfile>? related))
        {
            string? fromProfile = related.Select(p => p.Name.Trim()).FirstOrDefault(n => n.Length > 0);
            if (!string.IsNullOrWhiteSpace(fromProfile))
            {
                return fromProfile;
            }
        }

        return fromSlice ?? UnassignedPlanName;
    }

    private static List<PlanUsageTower> Towers(IEnumerable<PlanUsageSlice> slices) =>
        slices
            .GroupBy(s => s.SectorId)
            .Select(g => new PlanUsageTower(
                g.Key,
                string.IsNullOrWhiteSpace(g.Select(s => s.SectorName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)))
                    ? UnassignedTowerName
                    : g.Select(s => s.SectorName).First(n => !string.IsNullOrWhiteSpace(n))!.Trim(),
                g.Sum(s => s.Count),
                g.Where(s => s.IsActive).Sum(s => s.Count)))
            .OrderByDescending(t => t.Subscribers)
            .ThenBy(t => t.Name, StringComparer.CurrentCulture)
            .ToList();

    private static decimal Percent(int count, int total)
    {
        if (total <= 0 || count <= 0)
        {
            return 0m;
        }

        return Math.Round(count * 100m / total, 1, MidpointRounding.AwayFromZero);
    }

    private static string SpeedLabel(IReadOnlyList<PlanUsageProfile> profiles)
    {
        List<string> labels = profiles
            .Select(p =>
            {
                string down = $"{p.DownloadSpeed} {p.DownloadUnit}";
                string up = p.UploadSpeed is int upload
                    ? $"{upload} {p.UploadUnit ?? p.DownloadUnit}"
                    : down;
                return up == down ? down : $"{down} / {up}";
            })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return labels.Count == 0 ? "—" : string.Join(" · ", labels);
    }

    private static decimal SpeedMbps(IReadOnlyList<PlanUsageProfile> profiles, string displayName)
    {
        decimal fromProfiles = profiles.Count == 0
            ? 0m
            : profiles.Max(p => ToMbps(p.DownloadSpeed, p.DownloadUnit));
        return fromProfiles > 0m ? fromProfiles : ParseSpeedMbps(displayName);
    }

    private static decimal ToMbps(int speed, SpeedUnit unit) => unit switch
    {
        SpeedUnit.Kbps => Math.Round(speed / 1000m, 3, MidpointRounding.AwayFromZero),
        SpeedUnit.Gbps => speed * 1000m,
        _ => speed
    };

    private static decimal ParseSpeedMbps(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return 0m;
        }

        Match match = Regex.Match(name, @"(\d+(?:[.,]\d+)?)");
        if (!match.Success
            || !decimal.TryParse(
                match.Groups[1].Value.Replace(',', '.'),
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out decimal value))
        {
            return 0m;
        }

        string lower = name.ToLowerInvariant();
        if (lower.Contains("gbps", StringComparison.Ordinal) || lower.Contains("جيجا", StringComparison.Ordinal))
        {
            return value * 1000m;
        }

        if (lower.Contains("kbps", StringComparison.Ordinal) || lower.Contains("كيلو", StringComparison.Ordinal))
        {
            return Math.Round(value / 1000m, 3, MidpointRounding.AwayFromZero);
        }

        return value;
    }

    private static string PriceLabel(IReadOnlyList<PlanUsageProfile> profiles)
    {
        if (profiles.Count == 0)
        {
            return "—";
        }

        decimal min = profiles.Min(p => p.Price);
        decimal max = profiles.Max(p => p.Price);
        return min == max
            ? min.ToString("N0", CultureInfo.InvariantCulture)
            : $"{min.ToString("N0", CultureInfo.InvariantCulture)} – {max.ToString("N0", CultureInfo.InvariantCulture)}";
    }

    private static string BillingLabel(IReadOnlyList<PlanUsageProfile> profiles)
    {
        List<string> labels = profiles
            .Select(p => p.BillingCycle switch
            {
                BillingCycle.Daily => "يومي",
                BillingCycle.Weekly => "أسبوعي",
                BillingCycle.Monthly => "شهري",
                BillingCycle.Quarterly => "ربع سنوي",
                BillingCycle.SemiAnnual => "نصف سنوي",
                BillingCycle.Annual => "سنوي",
                BillingCycle.OneTime => "مرة واحدة",
                _ => p.BillingCycle.ToString()
            })
            .Distinct()
            .ToList();
        return labels.Count == 0 ? "—" : string.Join(" · ", labels);
    }
}
