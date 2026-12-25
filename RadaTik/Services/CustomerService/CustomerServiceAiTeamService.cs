using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceAiTeamService(ApplicationDbContext db) : ICustomerServiceAiTeamService
{
    private static readonly CustomerServiceAiAgentRole[] SeedRoles =
    [
        CustomerServiceAiAgentRole.Reception,
        CustomerServiceAiAgentRole.Faults,
        CustomerServiceAiAgentRole.Subscriptions,
        CustomerServiceAiAgentRole.Collection,
        CustomerServiceAiAgentRole.InternalCopilot,
        CustomerServiceAiAgentRole.Accountant,
        CustomerServiceAiAgentRole.Attendance,
        CustomerServiceAiAgentRole.Warehouse,
        CustomerServiceAiAgentRole.SalesManager,
        CustomerServiceAiAgentRole.SalesStaff,
        CustomerServiceAiAgentRole.PurchasingManager,
        CustomerServiceAiAgentRole.PurchasingStaff,
        CustomerServiceAiAgentRole.SocialMedia,
        CustomerServiceAiAgentRole.Advertising,
        CustomerServiceAiAgentRole.Development,
        CustomerServiceAiAgentRole.CybersecurityLead,
        CustomerServiceAiAgentRole.CybersecurityAnalyst,
        CustomerServiceAiAgentRole.HumanResources,
        CustomerServiceAiAgentRole.WarehouseStaff,
        CustomerServiceAiAgentRole.DevelopmentStaff,
        CustomerServiceAiAgentRole.TechnicalLead,
        CustomerServiceAiAgentRole.TechnicalAnalyst,
        CustomerServiceAiAgentRole.StudiesLead,
        CustomerServiceAiAgentRole.StudiesTrainer,
        CustomerServiceAiAgentRole.MikroTikScriptLead,
        CustomerServiceAiAgentRole.MikroTikScriptReviewer
    ];

    public async Task EnsureSeededAsync(int selectedOrCompanyNetworkId, CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        HashSet<CustomerServiceAiAgentRole> existing = await db.NetworkCustomerServiceAiAgents
            .AsNoTracking()
            .Where(a => a.NetworkId == companyId)
            .Select(a => a.Role)
            .ToHashSetAsync(ct);

        NetworkCustomerServiceSettings? settings = await db.NetworkCustomerServiceSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.NetworkId == companyId, ct);

        DateTime now = DateTime.UtcNow;
        bool dirty = false;
        foreach (CustomerServiceAiAgentRole role in SeedRoles)
        {
            if (existing.Contains(role))
            {
                continue;
            }

            bool enabledByDefault = role is CustomerServiceAiAgentRole.Reception
                or CustomerServiceAiAgentRole.Faults
                or CustomerServiceAiAgentRole.InternalCopilot
                or CustomerServiceAiAgentRole.CybersecurityLead
                or CustomerServiceAiAgentRole.CybersecurityAnalyst
                or CustomerServiceAiAgentRole.HumanResources
                or CustomerServiceAiAgentRole.TechnicalLead
                or CustomerServiceAiAgentRole.TechnicalAnalyst
                or CustomerServiceAiAgentRole.StudiesLead
                or CustomerServiceAiAgentRole.StudiesTrainer
                or CustomerServiceAiAgentRole.MikroTikScriptLead
                or CustomerServiceAiAgentRole.MikroTikScriptReviewer
                or CustomerServiceAiAgentRole.WarehouseStaff
                or CustomerServiceAiAgentRole.DevelopmentStaff;

            db.NetworkCustomerServiceAiAgents.Add(new NetworkCustomerServiceAiAgent
            {
                NetworkId = companyId,
                Role = role,
                DisplayName = CustomerServiceIntentRouter.DefaultDisplayName(role, settings?.AiDisplayName),
                Gender = settings?.AiGender ?? AiEmployeeGender.Female,
                IsEnabled = enabledByDefault,
                SystemPromptOverride = null,
                AllowedActions = CustomerServiceIntentRouter.DefaultAllowedActions(role),
                SortOrder = (int)role,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
            dirty = true;
        }

        // ترقية صلاحيات السوشال والإحالة للوكلاء الموجودين مسبقاً
        List<NetworkCustomerServiceAiAgent> upgradeAgents = await db.NetworkCustomerServiceAiAgents
            .Where(a => a.NetworkId == companyId && a.Role != CustomerServiceAiAgentRole.InternalCopilot)
            .ToListAsync(ct);
        foreach (NetworkCustomerServiceAiAgent agent in upgradeAgents)
        {
            CustomerServiceAiAllowedActions before = agent.AllowedActions;
            if (agent.Role is CustomerServiceAiAgentRole.SocialMedia or CustomerServiceAiAgentRole.Advertising
                && !agent.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.CreateSocialPost))
            {
                agent.AllowedActions |= CustomerServiceAiAllowedActions.CreateSocialPost;
            }

            if (!agent.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.ReferPeer))
            {
                agent.AllowedActions |= CustomerServiceAiAllowedActions.ReferPeer;
            }

            if (agent.Role is CustomerServiceAiAgentRole.TechnicalLead or CustomerServiceAiAgentRole.TechnicalAnalyst
                && !agent.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.PublishTechnicalReport))
            {
                agent.AllowedActions |= CustomerServiceAiAllowedActions.PublishTechnicalReport;
            }

            if (agent.Role is CustomerServiceAiAgentRole.StudiesLead or CustomerServiceAiAgentRole.StudiesTrainer
                && !agent.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.PublishStudyReport))
            {
                agent.AllowedActions |= CustomerServiceAiAllowedActions.PublishStudyReport;
            }

            if (agent.Role == CustomerServiceAiAgentRole.MikroTikScriptLead
                && !agent.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.DraftMikroTikScript))
            {
                agent.AllowedActions |= CustomerServiceAiAllowedActions.DraftMikroTikScript;
            }

            if (agent.Role == CustomerServiceAiAgentRole.MikroTikScriptReviewer
                && !agent.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.ReviewMikroTikScript))
            {
                agent.AllowedActions |= CustomerServiceAiAllowedActions.ReviewMikroTikScript;
            }

            if (agent.AllowedActions != before)
            {
                agent.UpdatedAtUtc = now;
                dirty = true;
            }
        }

        // بذرة معرفة التدريب: أضف العناوين الناقصة دون الكتابة فوق معرفة الشركة المعدّلة
        HashSet<string> existingTitles = await db.NetworkCustomerServiceKnowledgeEntries
            .AsNoTracking()
            .Where(k => k.NetworkId == companyId)
            .Select(k => k.Title)
            .ToHashSetAsync(ct);
        foreach (CustomerServiceAiKnowledgeSeed seed in CustomerServiceAiTrainingCatalog.KnowledgeSeeds)
        {
            if (existingTitles.Contains(seed.Title))
            {
                continue;
            }

            db.NetworkCustomerServiceKnowledgeEntries.Add(new NetworkCustomerServiceKnowledgeEntry
            {
                NetworkId = companyId,
                Title = seed.Title,
                Body = seed.Body,
                Tags = seed.Tags,
                IsEnabled = true,
                SortOrder = seed.Sort,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
            dirty = true;
        }

        if (dirty)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<CustomerServiceAiTeamSnapshot> GetTeamSnapshotAsync(
        int selectedOrCompanyNetworkId,
        CancellationToken ct = default)
    {
        await EnsureSeededAsync(selectedOrCompanyNetworkId, ct);
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);

        List<NetworkCustomerServiceAiAgent> agents = await db.NetworkCustomerServiceAiAgents
            .AsNoTracking()
            .Where(a => a.NetworkId == companyId)
            .OrderBy(a => a.SortOrder)
            .ThenBy(a => a.Id)
            .ToListAsync(ct);

        List<NetworkCustomerServiceKnowledgeEntry> knowledge = await db.NetworkCustomerServiceKnowledgeEntries
            .AsNoTracking()
            .Where(k => k.NetworkId == companyId)
            .OrderBy(k => k.SortOrder)
            .ThenBy(k => k.Id)
            .ToListAsync(ct);

        DateTime day = DateTime.UtcNow.Date;
        CustomerServiceAiMetricsDaily? metrics = await db.CustomerServiceAiMetricsDaily.AsNoTracking()
            .FirstOrDefaultAsync(m => m.NetworkId == companyId && m.DayUtc == day, ct);

        int replies = metrics?.AiReplies ?? 0;
        int handoffs = metrics?.Handoffs ?? 0;
        int denom = replies + handoffs;
        int selfServe = denom == 0 ? 0 : (int)Math.Round(100.0 * replies / denom);

        return new CustomerServiceAiTeamSnapshot
        {
            Agents = agents,
            Knowledge = knowledge,
            TodayMetrics = metrics,
            Kpi = new CustomerServiceAiKpiStrip
            {
                AiRepliesToday = replies,
                HandoffsToday = handoffs,
                TicketsToday = metrics?.TicketsCreated ?? 0,
                DraftsToday = metrics?.DraftsSaved ?? 0,
                CopilotToday = metrics?.CopilotSuggestions ?? 0,
                ReferralsToday = metrics?.Referrals ?? 0,
                SelfServePercent = selfServe
            }
        };
    }

    public async Task<SaveAiAgentResult> SaveAgentAsync(
        int selectedOrCompanyNetworkId,
        NetworkCustomerServiceAiAgent input,
        CancellationToken ct = default)
    {
        await EnsureSeededAsync(selectedOrCompanyNetworkId, ct);
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);

        NetworkCustomerServiceAiAgent? row = await db.NetworkCustomerServiceAiAgents
            .FirstOrDefaultAsync(a => a.Id == input.Id && a.NetworkId == companyId, ct);
        if (row == null)
        {
            return SaveAiAgentResult.NotFound;
        }

        if (input.IsEnabled && !await HasAiAgentEntitlementAsync(companyId, row.Role, ct))
        {
            return SaveAiAgentResult.EntitlementRequired;
        }

        row.DisplayName = string.IsNullOrWhiteSpace(input.DisplayName)
            ? CustomerServiceIntentRouter.DefaultDisplayName(row.Role, null)
            : Truncate(input.DisplayName.Trim(), 80);
        row.Gender = input.Gender is AiEmployeeGender.Male or AiEmployeeGender.Female
            ? input.Gender
            : AiEmployeeGender.Female;
        row.IsEnabled = input.IsEnabled;
        row.SystemPromptOverride = string.IsNullOrWhiteSpace(input.SystemPromptOverride)
            ? null
            : Truncate(input.SystemPromptOverride.Trim(), 2000);
        // احفظ الصلاحيات كما أُرسلت (بما فيها None). المساعد الداخلي يبقى Reply فقط.
        row.AllowedActions = row.Role == CustomerServiceAiAgentRole.InternalCopilot
            ? CustomerServiceAiAllowedActions.Reply
            : input.AllowedActions;
        row.SortOrder = input.SortOrder;
        row.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return SaveAiAgentResult.Saved;
    }

    private async Task<bool> HasAiAgentEntitlementAsync(
        int companyNetworkId,
        CustomerServiceAiAgentRole role,
        CancellationToken ct)
    {
        string featureKey = AiAgentFeatureCatalog.ToFeatureKey(role);
        bool hasPricing = await db.FeaturePricings.AsNoTracking()
            .AnyAsync(p => p.FeatureKey == featureKey && p.IsActive, ct);
        if (!hasPricing)
        {
            // لم يُسعَّر الدور بعد — لا تمنع التفعيل (توافق خلفي + اختبارات).
            return true;
        }

        return await CompanyServiceEntitlementResolver.HasEntitlementAsync(
            db,
            companyNetworkId,
            featureKey,
            cancellationToken: ct);
    }

    private async Task<HashSet<CustomerServiceAiAgentRole>> GetEntitledAiRolesAsync(
        int companyNetworkId,
        CancellationToken ct)
    {
        string[] keys = AiAgentFeatureCatalog.All.Select(d => d.FeatureKey).ToArray();
        DateTime now = DateTime.Now;

        HashSet<string> pricedKeys = await db.FeaturePricings
            .AsNoTracking()
            .Where(p => keys.Contains(p.FeatureKey) && p.IsActive)
            .Select(p => p.FeatureKey)
            .ToHashSetAsync(ct);

        HashSet<string> activeKeys = await db.NetworkServiceSubscriptions
            .AsNoTracking()
            .Where(s =>
                s.NetworkId == companyNetworkId
                && keys.Contains(s.FeatureKey)
                && s.Status == NetworkServiceSubscriptionStatus.Active
                && s.ExpiresAt > now)
            .Select(s => s.FeatureKey)
            .ToHashSetAsync(ct);

        HashSet<string> featureKeys = await db.NetworkFeatures
            .AsNoTracking()
            .Where(f =>
                f.NetworkId == companyNetworkId
                && keys.Contains(f.Key)
                && f.IsEnabled)
            .Select(f => f.Key)
            .ToHashSetAsync(ct);

        HashSet<CustomerServiceAiAgentRole> entitled = [];
        foreach (AiAgentFeatureCatalog.Definition def in AiAgentFeatureCatalog.All)
        {
            if (!pricedKeys.Contains(def.FeatureKey)
                || activeKeys.Contains(def.FeatureKey)
                || featureKeys.Contains(def.FeatureKey))
            {
                entitled.Add(def.Role);
            }
        }

        return entitled;
    }

    public async Task SaveKnowledgeAsync(
        int selectedOrCompanyNetworkId,
        NetworkCustomerServiceKnowledgeEntry input,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        DateTime now = DateTime.UtcNow;

        if (input.Id > 0)
        {
            NetworkCustomerServiceKnowledgeEntry? row = await db.NetworkCustomerServiceKnowledgeEntries
                .FirstOrDefaultAsync(k => k.Id == input.Id && k.NetworkId == companyId, ct);
            if (row == null)
            {
                return;
            }

            row.Title = Truncate(input.Title.Trim(), 160);
            row.Body = Truncate(input.Body.Trim(), 4000);
            row.Tags = string.IsNullOrWhiteSpace(input.Tags) ? null : Truncate(input.Tags.Trim(), 200);
            row.IsEnabled = input.IsEnabled;
            row.SortOrder = input.SortOrder;
            row.UpdatedAtUtc = now;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(input.Title) || string.IsNullOrWhiteSpace(input.Body))
            {
                return;
            }

            db.NetworkCustomerServiceKnowledgeEntries.Add(new NetworkCustomerServiceKnowledgeEntry
            {
                NetworkId = companyId,
                Title = Truncate(input.Title.Trim(), 160),
                Body = Truncate(input.Body.Trim(), 4000),
                Tags = string.IsNullOrWhiteSpace(input.Tags) ? null : Truncate(input.Tags.Trim(), 200),
                IsEnabled = input.IsEnabled,
                SortOrder = input.SortOrder,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteKnowledgeAsync(
        int selectedOrCompanyNetworkId,
        int knowledgeId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        NetworkCustomerServiceKnowledgeEntry? row = await db.NetworkCustomerServiceKnowledgeEntries
            .FirstOrDefaultAsync(k => k.Id == knowledgeId && k.NetworkId == companyId, ct);
        if (row == null)
        {
            return;
        }

        db.NetworkCustomerServiceKnowledgeEntries.Remove(row);
        await db.SaveChangesAsync(ct);
    }

    public async Task<NetworkCustomerServiceAiAgent?> ResolveAgentForIntentAsync(
        int companyNetworkId,
        CustomerServiceIntentCategory intent,
        CancellationToken ct = default)
    {
        await EnsureSeededAsync(companyNetworkId, ct);
        IReadOnlyList<CustomerServiceAiAgentRole> cascade = CustomerServiceIntentRouter.RoleCascade(intent);
        HashSet<CustomerServiceAiAgentRole> entitled = await GetEntitledAiRolesAsync(companyNetworkId, ct);

        List<NetworkCustomerServiceAiAgent> agents = await db.NetworkCustomerServiceAiAgents
            .AsNoTracking()
            .Where(a => a.NetworkId == companyNetworkId
                        && a.IsEnabled
                        && a.Role != CustomerServiceAiAgentRole.InternalCopilot)
            .OrderBy(a => a.SortOrder)
            .ToListAsync(ct);

        agents = agents.Where(a => entitled.Contains(a.Role)).ToList();

        foreach (CustomerServiceAiAgentRole role in cascade)
        {
            NetworkCustomerServiceAiAgent? match = agents.FirstOrDefault(a => a.Role == role);
            if (match != null)
            {
                return match;
            }
        }

        return agents.FirstOrDefault(a => a.Role == CustomerServiceAiAgentRole.Reception)
               ?? agents.FirstOrDefault();
    }

    public async Task<NetworkCustomerServiceAiAgent?> GetEnabledAgentByIdAsync(
        int companyNetworkId,
        int agentId,
        CancellationToken ct = default)
    {
        NetworkCustomerServiceAiAgent? agent = await db.NetworkCustomerServiceAiAgents.AsNoTracking()
            .FirstOrDefaultAsync(
                a => a.Id == agentId
                     && a.NetworkId == companyNetworkId
                     && a.IsEnabled
                     && a.Role != CustomerServiceAiAgentRole.InternalCopilot,
                ct);
        if (agent == null)
        {
            return null;
        }

        return await HasAiAgentEntitlementAsync(companyNetworkId, agent.Role, ct)
            ? agent
            : null;
    }

    public async Task<NetworkCustomerServiceAiAgent?> ResolveEnabledAgentByRoleAsync(
        int companyNetworkId,
        CustomerServiceAiAgentRole role,
        CancellationToken ct = default)
    {
        await EnsureSeededAsync(companyNetworkId, ct);
        if (!await HasAiAgentEntitlementAsync(companyNetworkId, role, ct))
        {
            return null;
        }

        return await db.NetworkCustomerServiceAiAgents.AsNoTracking()
            .FirstOrDefaultAsync(
                a => a.NetworkId == companyNetworkId
                     && a.Role == role
                     && a.IsEnabled,
                ct);
    }

    public async Task<string> BuildKnowledgeBlockAsync(
        int companyNetworkId,
        CustomerServiceAiAgentRole? role = null,
        CancellationToken ct = default)
    {
        List<NetworkCustomerServiceKnowledgeEntry> all = await db.NetworkCustomerServiceKnowledgeEntries
            .AsNoTracking()
            .Where(k => k.NetworkId == companyNetworkId && k.IsEnabled)
            .OrderBy(k => k.SortOrder)
            .ThenBy(k => k.Id)
            .ToListAsync(ct);

        List<NetworkCustomerServiceKnowledgeEntry> rows = role == null
            ? all.Take(14).ToList()
            : all
                .Where(k => CustomerServiceAiTrainingCatalog.KnowledgeMatchesRole(k.Tags, role.Value))
                .Take(14)
                .ToList();

        if (rows.Count == 0)
        {
            rows = all.Take(10).ToList();
        }

        if (rows.Count == 0)
        {
            return string.Empty;
        }

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("معرفة الشركة/التدريب (اعتمد عليها عند التطابق؛ لا تختلق خارجها):");
        foreach (NetworkCustomerServiceKnowledgeEntry k in rows)
        {
            sb.Append("- ").Append(k.Title).Append(": ").AppendLine(Truncate(k.Body, 500));
        }

        return sb.ToString();
    }

    public async Task IncrementMetricAsync(
        int companyNetworkId,
        Action<CustomerServiceAiMetricsDaily> mutate,
        CancellationToken ct = default)
    {
        DateTime day = DateTime.UtcNow.Date;
        CustomerServiceAiMetricsDaily? row = await db.CustomerServiceAiMetricsDaily
            .FirstOrDefaultAsync(m => m.NetworkId == companyNetworkId && m.DayUtc == day, ct);
        if (row == null)
        {
            row = new CustomerServiceAiMetricsDaily
            {
                NetworkId = companyNetworkId,
                DayUtc = day
            };
            db.CustomerServiceAiMetricsDaily.Add(row);
        }

        mutate(row);
        await db.SaveChangesAsync(ct);
    }

    private async Task<int> ResolveCompanyNetworkIdAsync(int selectedNetworkId, CancellationToken ct)
    {
        var selected = await db.Networks.AsNoTracking()
            .Where(n => n.Id == selectedNetworkId)
            .Select(n => new { n.Id, n.ParentNetworkId })
            .FirstOrDefaultAsync(ct);
        if (selected == null)
        {
            return selectedNetworkId;
        }

        return selected.ParentNetworkId ?? selected.Id;
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
