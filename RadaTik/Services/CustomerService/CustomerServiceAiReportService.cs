using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Documents;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceAiReportService(
    ApplicationDbContext db,
    ICustomerServiceAiTeamService aiTeam,
    ICompanyDocumentAppearanceService documentAppearance) : ICustomerServiceAiReportService
{
    public async Task<CustomerServiceAiTeamReport> BuildAsync(
        int selectedOrCompanyNetworkId,
        DateTime fromDateInclusiveLocal,
        DateTime toDateInclusiveLocal,
        CancellationToken ct = default)
    {
        await aiTeam.EnsureSeededAsync(selectedOrCompanyNetworkId, ct);
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);

        DateTime fromUtc = DateTime.SpecifyKind(fromDateInclusiveLocal.Date, DateTimeKind.Utc);
        DateTime toExclusive = DateTime.SpecifyKind(toDateInclusiveLocal.Date.AddDays(1), DateTimeKind.Utc);
        if (toExclusive <= fromUtc)
        {
            toExclusive = fromUtc.AddDays(1);
        }

        Network company = await db.Networks.AsNoTracking()
            .Where(n => n.Id == companyId)
            .Select(n => new Network { Id = n.Id, Name = n.Name })
            .FirstAsync(ct);

        List<NetworkCustomerServiceAiAgent> agents = await db.NetworkCustomerServiceAiAgents.AsNoTracking()
            .Where(a => a.NetworkId == companyId)
            .OrderBy(a => a.SortOrder)
            .ThenBy(a => a.Id)
            .ToListAsync(ct);

        List<int> scope = await PricingChargeHelperScope(companyId, ct);

        var messages = await (
            from m in db.CustomerServiceMessages.AsNoTracking()
            join c in db.CustomerServiceConversations.AsNoTracking() on m.ConversationId equals c.Id
            where m.Author == CustomerServiceMessageAuthor.Assistant
                  && m.AiAgentId != null
                  && m.CreatedAtUtc >= fromUtc
                  && m.CreatedAtUtc < toExclusive
                  && scope.Contains(c.NetworkId)
            select new
            {
                m.AiAgentId,
                m.SuggestedAction,
                Intent = c.IntentCategory
            }).ToListAsync(ct);

        var systemRefers = await (
            from m in db.CustomerServiceMessages.AsNoTracking()
            join c in db.CustomerServiceConversations.AsNoTracking() on m.ConversationId equals c.Id
            where m.Author == CustomerServiceMessageAuthor.System
                  && m.SuggestedAction == "refer"
                  && m.CreatedAtUtc >= fromUtc
                  && m.CreatedAtUtc < toExclusive
                  && scope.Contains(c.NetworkId)
            select new { m.AiAgentId, c.ReferredToAiAgentId }).ToListAsync(ct);

        // Note: ReferredToAiAgentId on conversation is current state; for historical use system message AiAgentId as from.
        // Incoming referrals approximated by current referrals to agent from system messages in period when body not parsed —
        // Count outbound by AiAgentId on refer system messages; inbound by matching ReferredToAiAgentId if still set in period is weak.
        // Better: count outbound from systemRefers.AiAgentId; inbound from conversations that have ReferredToAiAgentId and updated in range.
        var inbound = await db.CustomerServiceConversations.AsNoTracking()
            .Where(c => c.ReferredToAiAgentId != null
                        && c.UpdatedAtUtc >= fromUtc
                        && c.UpdatedAtUtc < toExclusive
                        && scope.Contains(c.NetworkId)
                        && c.AiReferralSummary != null)
            .GroupBy(c => c.ReferredToAiAgentId!.Value)
            .Select(g => new { AgentId = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        Dictionary<int, int> inboundMap = inbound.ToDictionary(x => x.AgentId, x => x.Count);

        var social = await db.CustomerServiceSocialPosts.AsNoTracking()
            .Where(p => p.NetworkId == companyId
                        && p.CreatedAtUtc >= fromUtc
                        && p.CreatedAtUtc < toExclusive)
            .GroupBy(p => p.CreatedByAiAgentId)
            .Select(g => new { AgentId = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        Dictionary<int, int> socialByAgent = social
            .Where(x => x.AgentId.HasValue)
            .ToDictionary(x => x.AgentId!.Value, x => x.Count);

        var rows = new List<CustomerServiceAiAgentReportRow>();
        foreach (NetworkCustomerServiceAiAgent agent in agents.Where(a => a.Role != CustomerServiceAiAgentRole.InternalCopilot))
        {
            var mine = messages.Where(m => m.AiAgentId == agent.Id).ToList();
            int replies = mine.Count;
            int handoffs = mine.Count(m => string.Equals(m.SuggestedAction, "handoff", StringComparison.OrdinalIgnoreCase));
            int tickets = mine.Count(m => string.Equals(m.SuggestedAction, "create_ticket", StringComparison.OrdinalIgnoreCase));
            int referOut = systemRefers.Count(r => r.AiAgentId == agent.Id);
            inboundMap.TryGetValue(agent.Id, out int referIn);
            socialByAgent.TryGetValue(agent.Id, out int posts);

            List<string> topIntents = mine
                .Where(m => m.Intent.HasValue)
                .GroupBy(m => m.Intent!.Value)
                .OrderByDescending(g => g.Count())
                .Take(3)
                .Select(g => CustomerServiceIntentRouter.IntentLabelArabic(g.Key) + $" ({g.Count()})")
                .ToList();

            rows.Add(new CustomerServiceAiAgentReportRow
            {
                AgentId = agent.Id,
                Role = agent.Role,
                DepartmentName = CustomerServiceIntentRouter.RoleLabelArabic(agent.Role),
                EmployeeName = agent.DisplayName,
                IsEnabled = agent.IsEnabled,
                Replies = replies,
                HumanHandoffs = handoffs,
                Tickets = tickets,
                SocialPosts = posts,
                ReferralsOut = referOut,
                ReferralsIn = referIn,
                TopIntents = topIntents
            });
        }

        int totalReplies = rows.Sum(r => r.Replies);
        int totalHandoffs = rows.Sum(r => r.HumanHandoffs);
        int denom = totalReplies + totalHandoffs;
        int selfServe = denom == 0 ? 0 : (int)Math.Round(100.0 * totalReplies / denom);
        CustomerServiceAiAgentReportRow? top = rows.OrderByDescending(r => r.Replies).FirstOrDefault();

        CompanyDocumentChrome chrome = await documentAppearance.GetChromeAsync(
            companyId,
            documentTitle: "تقرير فريق موظفي AI",
            subtitle: $"الفترة: {fromDateInclusiveLocal:yyyy/MM/dd} — {toDateInclusiveLocal:yyyy/MM/dd}",
            generatedAt: DateTime.Now.ToString("yyyy/MM/dd HH:mm"),
            ct: ct);

        return new CustomerServiceAiTeamReport
        {
            CompanyName = string.IsNullOrWhiteSpace(company.Name) ? "الشركة" : company.Name.Trim(),
            CompanyNetworkId = companyId,
            FromUtc = fromUtc,
            ToUtcExclusive = toExclusive,
            GeneratedAtLocal = DateTime.Now,
            Chrome = chrome,
            TotalReplies = totalReplies,
            TotalHandoffs = totalHandoffs,
            TotalTickets = rows.Sum(r => r.Tickets),
            TotalSocialPosts = rows.Sum(r => r.SocialPosts),
            TotalReferrals = rows.Sum(r => r.ReferralsOut),
            SelfServePercent = selfServe,
            TopDepartment = top?.DepartmentName,
            TopEmployee = top?.EmployeeName,
            Departments = rows
        };
    }

    public async Task<CustomerServiceAiAgentHubReport?> GetAgentReportAsync(
        int selectedOrCompanyNetworkId,
        int agentId,
        DateTime fromDateInclusiveLocal,
        DateTime toDateInclusiveLocal,
        CancellationToken ct = default)
    {
        CustomerServiceAiTeamReport team = await BuildAsync(
            selectedOrCompanyNetworkId, fromDateInclusiveLocal, toDateInclusiveLocal, ct);

        CustomerServiceAiAgentReportRow? row = team.Departments.FirstOrDefault(d => d.AgentId == agentId);
        if (row == null)
        {
            return null;
        }

        int denom = row.Replies + row.HumanHandoffs;
        int selfServe = denom == 0 ? 0 : (int)Math.Round(100.0 * row.Replies / denom);

        List<int> scope = await PricingChargeHelperScope(team.CompanyNetworkId, ct);
        var recentAgg = await (
            from m in db.CustomerServiceMessages.AsNoTracking()
            join c in db.CustomerServiceConversations.AsNoTracking() on m.ConversationId equals c.Id
            where m.Author == CustomerServiceMessageAuthor.Assistant
                  && m.AiAgentId == agentId
                  && m.CreatedAtUtc >= team.FromUtc
                  && m.CreatedAtUtc < team.ToUtcExclusive
                  && scope.Contains(c.NetworkId)
            group m by m.ConversationId
            into g
            orderby g.Max(x => x.CreatedAtUtc) descending
            select new
            {
                ConversationId = g.Key,
                LastActivityUtc = g.Max(x => x.CreatedAtUtc),
                MessageCountInPeriod = g.Count()
            }).Take(15).ToListAsync(ct);

        List<int> convIds = recentAgg.Select(x => x.ConversationId).ToList();
        Dictionary<int, CustomerServiceConversation> convMap = await db.CustomerServiceConversations.AsNoTracking()
            .Where(c => convIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var recent = recentAgg
            .Select(a =>
            {
                convMap.TryGetValue(a.ConversationId, out CustomerServiceConversation? c);
                return new CustomerServiceAiAgentConversationItem
                {
                    ConversationId = a.ConversationId,
                    Subject = c?.Subject,
                    ContactPhone = c?.ContactPhone,
                    Status = c?.Status ?? CustomerServiceConversationStatus.Open,
                    Intent = c?.IntentCategory,
                    LastActivityUtc = a.LastActivityUtc,
                    MessageCountInPeriod = a.MessageCountInPeriod
                };
            }).ToList();

        CompanyDocumentChrome chrome = await documentAppearance.GetChromeAsync(
            team.CompanyNetworkId,
            documentTitle: $"تقرير موظف AI — {row.EmployeeName}",
            subtitle:
                $"{row.DepartmentName} · الفترة: {fromDateInclusiveLocal:yyyy/MM/dd} — {toDateInclusiveLocal:yyyy/MM/dd}",
            generatedAt: DateTime.Now.ToString("yyyy/MM/dd HH:mm"),
            ct: ct);

        return new CustomerServiceAiAgentHubReport
        {
            CompanyName = team.CompanyName,
            CompanyNetworkId = team.CompanyNetworkId,
            FromUtc = team.FromUtc,
            ToUtcExclusive = team.ToUtcExclusive,
            GeneratedAtLocal = DateTime.Now,
            Chrome = chrome,
            Agent = row,
            RoleTasks = CustomerServiceIntentRouter.RoleTasksArabic(row.Role),
            RecentConversations = recent,
            SelfServePercent = selfServe
        };
    }

    private async Task<List<int>> PricingChargeHelperScope(int companyId, CancellationToken ct)
    {
        // نفس نطاق الشركة المستخدم في خدمة العملاء
        return await Helpers.PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, companyId, ct);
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
}
