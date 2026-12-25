using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services.CustomerService;

public sealed partial class CustomerServiceAiWorkforceService(
    ApplicationDbContext db,
    ICustomerServiceAiTeamService aiTeam,
    ICustomerServiceAiReportService aiReport,
    ILogger<CustomerServiceAiWorkforceService> logger) : ICustomerServiceAiWorkforceService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public async Task<AiWorkforceDashboard> GetDashboardAsync(
        int selectedOrCompanyNetworkId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        await aiTeam.EnsureSeededAsync(companyId, ct);

        NetworkCustomerServiceSettings? settings = await db.NetworkCustomerServiceSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.NetworkId == companyId, ct);
        AiDutyDayRoster roster = CustomerServiceAiDutyRoster.BuildFromSettings(settings);
        AiDutySlot current = CustomerServiceAiDutyRoster.GetCurrentSlot(roster);

        List<NetworkCustomerServiceAiAgent> agents = await db.NetworkCustomerServiceAiAgents.AsNoTracking()
            .Where(a => a.NetworkId == companyId && a.Role != CustomerServiceAiAgentRole.InternalCopilot)
            .OrderBy(a => a.SortOrder)
            .ThenBy(a => a.Id)
            .ToListAsync(ct);

        DateTime dayStart = roster.DayLocal;
        DateTime dayEnd = dayStart.AddDays(1);
        DateTime dayStartUtc = DamascusDayStartUtc(dayStart);
        DateTime dayEndUtc = DamascusDayStartUtc(dayEnd);

        var replyCounts = await (
            from m in db.CustomerServiceMessages.AsNoTracking()
            join c in db.CustomerServiceConversations.AsNoTracking() on m.ConversationId equals c.Id
            where m.Author == CustomerServiceMessageAuthor.Assistant
                  && m.AiAgentId != null
                  && m.CreatedAtUtc >= dayStartUtc
                  && m.CreatedAtUtc < dayEndUtc
                  && c.NetworkId == companyId
            group m by m.AiAgentId into g
            select new { AgentId = g.Key!.Value, Count = g.Count() }
        ).ToListAsync(ct);
        Dictionary<int, int> repliesByAgent = replyCounts.ToDictionary(x => x.AgentId, x => x.Count);

        DateTime today = roster.DayLocal;
        List<CustomerServiceAiSlackAlert> alerts = await db.CustomerServiceAiSlackAlerts.AsNoTracking()
            .Include(a => a.AiAgent)
            .Where(a => a.NetworkId == companyId && a.DayLocal == today)
            .OrderByDescending(a => a.NotifiedAtUtc)
            .ToListAsync(ct);
        HashSet<int> alerted = alerts.Select(a => a.AiAgentId).ToHashSet();

        List<CustomerServiceAiWorkReport> recent = await db.CustomerServiceAiWorkReports.AsNoTracking()
            .Where(r => r.NetworkId == companyId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Take(12)
            .ToListAsync(ct);

        var statuses = agents.Select(a => new AiWorkforceAgentStatus
        {
            AgentId = a.Id,
            DisplayName = a.DisplayName,
            Role = a.Role,
            Department = CustomerServiceAiOrg.DepartmentOf(a.Role),
            IsEnabled = a.IsEnabled,
            IsLead = CustomerServiceAiOrg.IsDepartmentLead(a.Role),
            CurrentSlot = current,
            RepliesToday = repliesByAgent.GetValueOrDefault(a.Id),
            SlackAlertedToday = alerted.Contains(a.Id)
        }).ToList();

        return new AiWorkforceDashboard
        {
            Roster = roster,
            CurrentSlot = current,
            Agents = statuses,
            SlackAlertsToday = alerts,
            RecentReports = recent,
            SoftScheduleNote = true
        };
    }

    public async Task<int> DetectAndNotifySlackAsync(
        int selectedOrCompanyNetworkId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        NetworkCustomerServiceSettings? settings = await db.NetworkCustomerServiceSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.NetworkId == companyId, ct);
        if (settings is not { AiEmployeeEnabled: true })
        {
            return 0;
        }

        AiDutyDayRoster roster = CustomerServiceAiDutyRoster.BuildFromSettings(settings);
        AiDutySlot current = CustomerServiceAiDutyRoster.GetCurrentSlot(roster);
        if (current.Kind != AiDutySlotKind.Work)
        {
            return 0;
        }

        // لا تنبّه في أول ساعة ونصف من الدوام التنظيمي
        DateTime now = AppClock.Now;
        DateTime dayStart = roster.DayLocal.AddHours(roster.BusinessStartHour);
        if (now < dayStart.AddHours(1.5))
        {
            return 0;
        }

        DateTime dayStartUtc = DamascusDayStartUtc(roster.DayLocal);
        DateTime dayEndUtc = DamascusDayStartUtc(roster.DayLocal.AddDays(1));
        DateTime staleBeforeUtc = DateTime.UtcNow.AddMinutes(-20);

        List<CustomerServiceConversation> openConvs = await db.CustomerServiceConversations.AsNoTracking()
            .Where(c => c.NetworkId == companyId
                        && (c.Status == CustomerServiceConversationStatus.Open
                            || c.Status == CustomerServiceConversationStatus.WaitingHuman))
            .Select(c => new CustomerServiceConversation
            {
                Id = c.Id,
                ActiveAiAgentId = c.ActiveAiAgentId,
                ReferredToAiAgentId = c.ReferredToAiAgentId,
                UpdatedAtUtc = c.UpdatedAtUtc
            })
            .ToListAsync(ct);

        if (openConvs.Count == 0)
        {
            return 0;
        }

        List<int> openIds = openConvs.Select(c => c.Id).ToList();
        var openMsgs = await db.CustomerServiceMessages.AsNoTracking()
            .Where(m => openIds.Contains(m.ConversationId))
            .Select(m => new { m.ConversationId, m.Author, m.CreatedAtUtc, m.Id })
            .ToListAsync(ct);
        var lastByConv = openMsgs
            .GroupBy(m => m.ConversationId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).First());
        Dictionary<int, DateTime> lastAt = lastByConv.ToDictionary(x => x.Key, x => x.Value.CreatedAtUtc);
        Dictionary<int, CustomerServiceMessageAuthor> lastAuthorByConv =
            lastByConv.ToDictionary(x => x.Key, x => x.Value.Author);

        // عمل موجّه فعلاً: محادثة مفتوحة آخر رسالة فيها من عميل/موظف وبلا رد AI منذ ≥20 دقيقة
        var pendingByAgent = new HashSet<int>();
        bool hasUnassignedPending = false;
        foreach (CustomerServiceConversation conv in openConvs)
        {
            if (!lastAt.TryGetValue(conv.Id, out DateTime lastUtc) || lastUtc > staleBeforeUtc)
            {
                continue;
            }

            if (!lastAuthorByConv.TryGetValue(conv.Id, out CustomerServiceMessageAuthor author)
                || author is CustomerServiceMessageAuthor.Assistant or CustomerServiceMessageAuthor.System)
            {
                continue;
            }

            int? owner = conv.ReferredToAiAgentId ?? conv.ActiveAiAgentId;
            if (owner is > 0)
            {
                pendingByAgent.Add(owner.Value);
            }
            else
            {
                hasUnassignedPending = true;
            }
        }

        if (pendingByAgent.Count == 0 && !hasUnassignedPending)
        {
            return 0;
        }

        List<NetworkCustomerServiceAiAgent> agents = await db.NetworkCustomerServiceAiAgents
            .AsNoTracking()
            .Where(a => a.NetworkId == companyId
                        && a.IsEnabled
                        && a.Role != CustomerServiceAiAgentRole.InternalCopilot)
            .ToListAsync(ct);

        HashSet<int> activeAgents = await LoadActiveAgentIdsTodayAsync(companyId, dayStartUtc, dayEndUtc, ct);

        DateTime today = roster.DayLocal;
        HashSet<int> already = await db.CustomerServiceAiSlackAlerts.AsNoTracking()
            .Where(a => a.NetworkId == companyId && a.DayLocal == today)
            .Select(a => a.AiAgentId)
            .ToHashSetAsync(ct);

        int notified = 0;
        foreach (NetworkCustomerServiceAiAgent agent in agents)
        {
            if (already.Contains(agent.Id) || activeAgents.Contains(agent.Id))
            {
                continue;
            }

            bool expected =
                pendingByAgent.Contains(agent.Id)
                || (hasUnassignedPending && agent.Role == CustomerServiceAiAgentRole.Reception);
            if (!expected)
            {
                continue;
            }

            string reason =
                $"الموظف «{agent.DisplayName}» ({CustomerServiceIntentRouter.RoleLabelArabic(agent.Role)}) " +
                $"عليه عمل موجّه بلا رد منذ أكثر من 20 دقيقة أثناء شريحة «{current.TitleArabic}».";

            db.CustomerServiceAiSlackAlerts.Add(new CustomerServiceAiSlackAlert
            {
                NetworkId = companyId,
                AiAgentId = agent.Id,
                DayLocal = today,
                ReasonArabic = Truncate(reason, 500),
                NotifiedAtUtc = DateTime.UtcNow
            });

            await NotifyManagersAsync(
                companyId,
                $"AiSlack:{companyId}:{agent.Id}:{today:yyyyMMdd}",
                "تقاعس موظف AI",
                reason,
                ct);

            notified++;
        }

        if (notified > 0)
        {
            await db.SaveChangesAsync(ct);
        }

        return notified;
    }

    private async Task<HashSet<int>> LoadActiveAgentIdsTodayAsync(
        int companyId,
        DateTime dayStartUtc,
        DateTime dayEndUtc,
        CancellationToken ct)
    {
        HashSet<int> active = (await (
            from m in db.CustomerServiceMessages.AsNoTracking()
            join c in db.CustomerServiceConversations.AsNoTracking() on m.ConversationId equals c.Id
            where m.Author == CustomerServiceMessageAuthor.Assistant
                  && m.AiAgentId != null
                  && m.CreatedAtUtc >= dayStartUtc
                  && m.CreatedAtUtc < dayEndUtc
                  && c.NetworkId == companyId
            select m.AiAgentId!.Value
        ).Distinct().ToListAsync(ct)).ToHashSet();

        foreach (int id in await db.CustomerServiceSocialPosts.AsNoTracking()
                     .Where(p => p.NetworkId == companyId
                                 && p.CreatedByAiAgentId != null
                                 && p.CreatedAtUtc >= dayStartUtc
                                 && p.CreatedAtUtc < dayEndUtc)
                     .Select(p => p.CreatedByAiAgentId!.Value)
                     .Distinct()
                     .ToListAsync(ct))
        {
            active.Add(id);
        }

        var mtAgents = await db.CustomerServiceMikroTikScriptDrafts.AsNoTracking()
            .Where(d => d.NetworkId == companyId
                        && d.UpdatedAtUtc >= dayStartUtc
                        && d.UpdatedAtUtc < dayEndUtc
                        && (d.CreatedByAiAgentId != null || d.ReviewedByAiAgentId != null))
            .Select(d => new { d.CreatedByAiAgentId, d.ReviewedByAiAgentId })
            .ToListAsync(ct);
        foreach (int? id in mtAgents.SelectMany(x => new int?[] { x.CreatedByAiAgentId, x.ReviewedByAiAgentId }))
        {
            if (id is > 0)
            {
                active.Add(id.Value);
            }
        }

        foreach (int id in await db.CustomerServiceAiTechnicalReports.AsNoTracking()
                     .Where(r => r.NetworkId == companyId
                                 && r.CreatedByAiAgentId != null
                                 && r.CreatedAtUtc >= dayStartUtc
                                 && r.CreatedAtUtc < dayEndUtc)
                     .Select(r => r.CreatedByAiAgentId!.Value)
                     .Distinct()
                     .ToListAsync(ct))
        {
            active.Add(id);
        }

        foreach (int id in await db.CustomerServiceAiStudyReports.AsNoTracking()
                     .Where(r => r.NetworkId == companyId
                                 && r.CreatedByAiAgentId != null
                                 && r.CreatedAtUtc >= dayStartUtc
                                 && r.CreatedAtUtc < dayEndUtc)
                     .Select(r => r.CreatedByAiAgentId!.Value)
                     .Distinct()
                     .ToListAsync(ct))
        {
            active.Add(id);
        }

        return active;
    }

    private static DateTime DamascusDayStartUtc(DateTime damascusDate)
    {
        DateTime local = DateTime.SpecifyKind(damascusDate.Date, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, AppClock.Zone);
    }

    public async Task<int> DetectAndNotifySlackForAllCompaniesAsync(CancellationToken ct = default)
    {
        List<int> companyIds = await db.NetworkCustomerServiceSettings.AsNoTracking()
            .Where(s => s.AiEmployeeEnabled)
            .Select(s => s.NetworkId)
            .ToListAsync(ct);

        int total = 0;
        foreach (int id in companyIds)
        {
            try
            {
                total += await DetectAndNotifySlackAsync(id, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "AI slack detect failed for network {NetworkId}", id);
            }
        }

        return total;
    }

}
