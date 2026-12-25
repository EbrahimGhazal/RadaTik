using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.MikroTikProgramming;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services.MikroTikProgramming;

public sealed class MikroTikProgrammingService(
    ApplicationDbContext db,
    IRouterOsScriptGenerator generator) : IMikroTikProgrammingService
{
    public const int MaxProjectsPerCompany = 30;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public async Task<int> ResolveCompanyNetworkIdAsync(int userNetworkId, CancellationToken ct = default)
    {
        int? parent = await db.Networks.AsNoTracking()
            .Where(n => n.Id == userNetworkId)
            .Select(n => n.ParentNetworkId)
            .FirstOrDefaultAsync(ct);
        return parent ?? userNetworkId;
    }

    public async Task<bool> HasActiveSubscriptionAsync(int companyNetworkId, CancellationToken ct = default)
    {
        DateTime now = DateTime.Now;
        return await db.NetworkServiceSubscriptions.AsNoTracking().AnyAsync(s =>
            s.NetworkId == companyNetworkId
            && s.FeatureKey == FeatureKeys.MikroTikProgramming
            && s.Status == NetworkServiceSubscriptionStatus.Active
            && s.ExpiresAt > now, ct);
    }

    public async Task<IReadOnlyList<SpeedProfileIntent>> LoadCompanyProfilesAsync(int companyNetworkId, CancellationToken ct = default)
    {
        List<int> networkIds = await db.Networks.AsNoTracking()
            .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
            .Select(n => n.Id)
            .ToListAsync(ct);

        List<Profile> profiles = await db.Profiles.AsNoTracking()
            .Where(p => p.NetworkId != null && networkIds.Contains(p.NetworkId.Value))
            .OrderBy(p => p.Name)
            .ToListAsync(ct);

        return UniqueProfiles(profiles.Select(ToSpeedProfile).ToList());
    }

    public MikroTikProgramIntent CreateDefaultIntent(string scenarioKey)
    {
        string key = MikroTikScenarioKeys.IsKnown(scenarioKey) ? scenarioKey : MikroTikScenarioKeys.PppoeServer;
        var intent = new MikroTikProgramIntent
        {
            ScenarioKey = key,
            Title = MikroTikScenarioCatalog.Get(key).Title,
            EnablePppoe = key is MikroTikScenarioKeys.PppoeServer or MikroTikScenarioKeys.IspEdge or MikroTikScenarioKeys.Custom,
            EnableHotspot = key is MikroTikScenarioKeys.Hotspot or MikroTikScenarioKeys.IspEdge,
            EnableWifi = key is MikroTikScenarioKeys.WifiRouter or MikroTikScenarioKeys.CapsMan,
            EnableVlans = key == MikroTikScenarioKeys.OfficeVlans
        };

        MikroTikInterfaceInventory inventory = MikroTikBoardCatalog.BuildInventory(
            intent.BoardKey, intent.EtherCount, intent.SfpCount, intent.SfpPlusCount,
            intent.WifiCount, intent.WifiPackage, intent.RouterOsMajor);
        string wan = MikroTikBoardCatalog.DefaultWan(inventory);
        intent.Wans =
        [
            new WanLinkIntent { Name = "WAN1", Interface = wan, Mode = WanAddressingMode.DhcpClient }
        ];
        intent.LanPorts = inventory.Ethernet.Where(p => !string.Equals(p, wan, StringComparison.OrdinalIgnoreCase)).ToList();
        intent.ManagementCidr = key switch
        {
            MikroTikScenarioKeys.PppoeServer => intent.Pppoe.SubscriberCidr,
            MikroTikScenarioKeys.Hotspot => "10.20.20.0/24",
            MikroTikScenarioKeys.IspEdge => intent.Pppoe.SubscriberCidr + ",10.20.20.0/24",
            _ => intent.ManagementCidr
        };
        intent.Pppoe.Profiles =
        [
            new SpeedProfileIntent { Name = "plan-4m", RateLimit = "4M/1M" },
            new SpeedProfileIntent { Name = "plan-8m", RateLimit = "8M/2M" },
            new SpeedProfileIntent { Name = "plan-16m", RateLimit = "16M/4M" }
        ];
        return intent;
    }

    public async Task<MikroTikProgramProject> SaveGeneratedAsync(
        int companyNetworkId,
        string userId,
        MikroTikProgramIntent intent,
        int? projectId,
        CancellationToken ct = default)
    {
        if (intent.ImportCompanyProfiles && intent.Pppoe.Profiles.Count == 0)
        {
            intent.Pppoe.Profiles = (await LoadCompanyProfilesAsync(companyNetworkId, ct)).ToList();
        }

        intent.Pppoe.Profiles = UniqueProfiles(intent.Pppoe.Profiles.Select((profile, index) =>
        {
            profile.Name = RouterOsSafe(profile.Name, index + 1);
            profile.RateLimit = NormalizeRateLimit(profile.RateLimit);
            return profile;
        }).ToList());

        MikroTikProgramGenerationResult generated = generator.Generate(intent);
        if (!generated.Success)
        {
            throw new InvalidOperationException(string.Join(" ", generated.Errors));
        }

        DateTime now = DateTime.UtcNow;
        MikroTikProgramProject? row = null;
        if (projectId is > 0)
        {
            row = await db.MikroTikProgramProjects
                .FirstOrDefaultAsync(p => p.Id == projectId && p.NetworkId == companyNetworkId, ct);
        }

        if (row == null)
        {
            int count = await db.MikroTikProgramProjects.CountAsync(p => p.NetworkId == companyNetworkId, ct);
            if (count >= MaxProjectsPerCompany)
            {
                throw new InvalidOperationException($"بلغت الحد الأقصى للمشاريع المحفوظة ({MaxProjectsPerCompany}). احذف مشروعاً قديماً أولاً.");
            }

            row = new MikroTikProgramProject
            {
                NetworkId = companyNetworkId,
                CreatedByUserId = userId,
                CreatedAtUtc = now
            };
            db.MikroTikProgramProjects.Add(row);
        }

        row.Title = string.IsNullOrWhiteSpace(intent.Title)
            ? MikroTikScenarioCatalog.Get(intent.ScenarioKey).Title
            : intent.Title.Trim();
        row.ScenarioKey = intent.ScenarioKey;
        row.TargetMode = intent.TargetMode;
        row.WorkMode = intent.WorkMode;
        row.BoardModel = intent.BoardModel.Trim();
        row.RouterOsMajor = intent.RouterOsMajor;
        row.IntentJson = JsonSerializer.Serialize(intent, JsonOpts);
        row.ScriptBody = generated.ScriptBody;
        row.Instructions = generated.Instructions;
        row.Warnings = generated.Warnings;
        row.RiskFlagsJson = generated.RiskFlagsJson;
        row.Status = MikroTikProgramStatus.Ready;
        row.UpdatedAtUtc = now;
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<IReadOnlyList<MikroTikProgramProject>> ListAsync(int companyNetworkId, CancellationToken ct = default) =>
        await db.MikroTikProgramProjects.AsNoTracking()
            .Where(p => p.NetworkId == companyNetworkId)
            .OrderByDescending(p => p.UpdatedAtUtc)
            .ToListAsync(ct);

    public Task<MikroTikProgramProject?> GetAsync(int companyNetworkId, int projectId, CancellationToken ct = default) =>
        db.MikroTikProgramProjects.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == projectId && p.NetworkId == companyNetworkId, ct);

    public async Task<bool> DeleteAsync(int companyNetworkId, int projectId, CancellationToken ct = default)
    {
        MikroTikProgramProject? row = await db.MikroTikProgramProjects
            .FirstOrDefaultAsync(p => p.Id == projectId && p.NetworkId == companyNetworkId, ct);
        if (row == null)
        {
            return false;
        }

        db.MikroTikProgramProjects.Remove(row);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public static MikroTikProgramIntent DeserializeIntent(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<MikroTikProgramIntent>(json, JsonOpts) ?? new MikroTikProgramIntent();
        }
        catch (JsonException)
        {
            return new MikroTikProgramIntent();
        }
    }

    private static SpeedProfileIntent ToSpeedProfile(Profile profile)
    {
        string rate = !string.IsNullOrWhiteSpace(profile.MikroTikRateLimit)
            ? profile.MikroTikRateLimit.Trim()
            : $"{FormatSpeed(profile.DownloadSpeed, profile.DownloadSpeedUnit)}/{FormatSpeed(profile.UploadSpeed ?? profile.DownloadSpeed, profile.UploadSpeedUnit ?? profile.DownloadSpeedUnit)}";

        return new SpeedProfileIntent
        {
            Name = RouterOsSafe(profile.Name, profile.Id),
            RateLimit = NormalizeRateLimit(rate),
            LocalAddress = profile.MikroTikLocalAddress,
            RemotePool = profile.MikroTikRemoteAddress,
            OnlyOne = profile.MikroTikOnlyOne
        };
    }

    private static string FormatSpeed(int speed, SpeedUnit unit) => unit switch
    {
        SpeedUnit.Kbps => speed + "k",
        SpeedUnit.Gbps => speed + "G",
        _ => speed + "M"
    };

    private static string NormalizeRateLimit(string rate)
    {
        string first = rate.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? rate;
        return MikroTikProgramIntentValidator.IsRateLimit(first) ? first : "10M/10M";
    }

    private static string RouterOsSafe(string name, int profileId)
    {
        string cleaned = new string(name.Trim()
            .Select(c => c <= 127 && (char.IsLetterOrDigit(c) || c is '-' or '_') ? c : '-')
            .ToArray())
            .Trim('-');
        while (cleaned.Contains("--", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("--", "-", StringComparison.Ordinal);
        }

        if (string.IsNullOrWhiteSpace(cleaned) || !MikroTikProgramIntentValidator.IsSafeName(cleaned))
        {
            cleaned = "plan-" + profileId;
        }

        return cleaned[..Math.Min(cleaned.Length, 32)];
    }

    private static List<SpeedProfileIntent> UniqueProfiles(List<SpeedProfileIntent> profiles)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < profiles.Count; i++)
        {
            SpeedProfileIntent profile = profiles[i];
            string baseName = RouterOsSafe(profile.Name, i + 1);
            string candidate = baseName;
            int suffix = 2;
            while (!used.Add(candidate))
            {
                string tail = "-" + suffix;
                candidate = baseName[..Math.Min(baseName.Length, 32 - tail.Length)] + tail;
                suffix++;
            }

            profile.Name = candidate;
        }

        return profiles;
    }
}
