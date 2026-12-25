using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services.CustomerService;

public sealed partial class CustomerServiceAiWorkforceService
{
    public async Task<AiWorkReportResult> CreateWorkReportAsync(
        int selectedOrCompanyNetworkId,
        AiWorkReportPeriod period,
        int? aiAgentId,
        string? actorUserId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        NetworkCustomerServiceSettings? settings = await db.NetworkCustomerServiceSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.NetworkId == companyId, ct);
        AiDutyDayRoster roster = CustomerServiceAiDutyRoster.BuildFromSettings(settings);

        (DateTime fromLocal, DateTime toLocal) = ResolvePeriodWindow(period);
        string periodLabel = period switch
        {
            AiWorkReportPeriod.Weekly => "أسبوعي",
            AiWorkReportPeriod.Monthly => "شهري",
            _ => "يومي"
        };

        CustomerServiceAiTeamReport? team = null;
        CustomerServiceAiAgentHubReport? agentHub = null;
        string title;
        var sb = new StringBuilder();

        sb.AppendLine($"تقرير سير عمل AI ({periodLabel})");
        sb.AppendLine($"الفترة: {fromLocal:yyyy/MM/dd} → {toLocal:yyyy/MM/dd}");
        sb.AppendLine();
        sb.AppendLine("الجدول التنظيمي اليومي (لا يوقف ردود العملاء):");
        sb.AppendLine($"- عمل: {roster.WorkMinutes} د · استراحة: {roster.RestMinutes} د · وجبات: {roster.MealMinutes} د · تدريب: {roster.TrainingMinutes} د");
        foreach (AiDutySlot slot in roster.Slots)
        {
            sb.AppendLine(
                $"  • {slot.StartLocal:HH:mm}-{slot.EndLocal:HH:mm} {slot.TitleArabic} ({CustomerServiceAiDutyRoster.KindLabelArabic(slot.Kind)})");
        }

        sb.AppendLine();

        if (aiAgentId is > 0)
        {
            agentHub = await aiReport.GetAgentReportAsync(companyId, aiAgentId.Value, fromLocal, toLocal, ct);
            if (agentHub == null)
            {
                throw new InvalidOperationException("الموظف غير موجود.");
            }

            title = $"تقرير {periodLabel} — {agentHub.Agent.EmployeeName}";
            sb.AppendLine($"الموظف: {agentHub.Agent.EmployeeName} · القسم: {agentHub.Agent.DepartmentName}");
            sb.AppendLine(
                $"ردود: {agentHub.Agent.Replies} · تحويل بشري: {agentHub.Agent.HumanHandoffs} · تذاكر: {agentHub.Agent.Tickets} · إحالات: {agentHub.Agent.ReferralsOut}");
            sb.AppendLine($"نسبة الخدمة الذاتية تقريباً: {agentHub.SelfServePercent}%");
        }
        else
        {
            team = await aiReport.BuildAsync(companyId, fromLocal, toLocal, ct);
            title = $"تقرير سير عمل الفريق ({periodLabel})";
            sb.AppendLine($"الشركة: {team.CompanyName}");
            sb.AppendLine(
                $"إجمالي ردود: {team.TotalReplies} · تحويلات: {team.TotalHandoffs} · تذاكر: {team.TotalTickets} · إحالات: {team.TotalReferrals}");
            sb.AppendLine($"أعلى قسم: {team.TopDepartment ?? "—"} · أعلى موظف: {team.TopEmployee ?? "—"}");
            foreach (CustomerServiceAiAgentReportRow row in team.Departments)
            {
                sb.AppendLine(
                    $"- [{row.DepartmentName}] {row.EmployeeName}: ردود={row.Replies} تحويل={row.HumanHandoffs} تذاكر={row.Tickets}");
            }
        }

        DateTime alertFrom = fromLocal.Date;
        DateTime alertTo = toLocal.Date;
        List<CustomerServiceAiSlackAlert> slack = await db.CustomerServiceAiSlackAlerts.AsNoTracking()
            .Include(a => a.AiAgent)
            .Where(a => a.NetworkId == companyId
                        && a.DayLocal >= alertFrom
                        && a.DayLocal <= alertTo
                        && (aiAgentId == null || a.AiAgentId == aiAgentId))
            .OrderByDescending(a => a.DayLocal)
            .Take(40)
            .ToListAsync(ct);

        sb.AppendLine();
        if (slack.Count == 0)
        {
            sb.AppendLine("تنبيهات التقاعس في الفترة: لا يوجد.");
        }
        else
        {
            sb.AppendLine($"تنبيهات التقاعس في الفترة: {slack.Count}");
            foreach (CustomerServiceAiSlackAlert a in slack.Take(15))
            {
                sb.AppendLine($"- {a.DayLocal:yyyy/MM/dd}: {a.AiAgent?.DisplayName ?? ("#" + a.AiAgentId)} — {a.ReasonArabic}");
            }
        }

        string summary = Truncate(sb.ToString().Trim(), 16000);
        object payload = new
        {
            period = period.ToString(),
            fromLocal,
            toLocal,
            agentId = aiAgentId,
            roster = new
            {
                roster.WorkMinutes,
                roster.RestMinutes,
                roster.MealMinutes,
                roster.TrainingMinutes,
                slots = roster.Slots.Select(s => new
                {
                    kind = s.Kind.ToString(),
                    s.TitleArabic,
                    start = s.StartLocal,
                    end = s.EndLocal
                })
            },
            slackCount = slack.Count,
            teamTotals = team == null
                ? null
                : new { team.TotalReplies, team.TotalHandoffs, team.TotalTickets, team.TotalReferrals },
            agentTotals = agentHub == null
                ? null
                : new
                {
                    agentHub.Agent.Replies,
                    agentHub.Agent.HumanHandoffs,
                    agentHub.Agent.Tickets,
                    agentHub.SelfServePercent
                }
        };

        var saved = new CustomerServiceAiWorkReport
        {
            NetworkId = companyId,
            AiAgentId = aiAgentId,
            Period = period,
            Title = Truncate(title, 200),
            SummaryArabic = summary,
            PayloadJson = JsonSerializer.Serialize(payload, JsonOpts),
            PeriodFromLocal = fromLocal,
            PeriodToLocal = toLocal,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = string.IsNullOrWhiteSpace(actorUserId) ? null : Truncate(actorUserId, 450)
        };
        db.CustomerServiceAiWorkReports.Add(saved);
        await db.SaveChangesAsync(ct);

        return new AiWorkReportResult
        {
            Saved = saved,
            TeamReport = team,
            AgentReport = agentHub,
            RosterSample = roster,
            ScheduleSummaryArabic =
                $"عمل {roster.WorkMinutes}د · استراحة {roster.RestMinutes}د · وجبات {roster.MealMinutes}د · تدريب {roster.TrainingMinutes}د"
        };
    }

    public async Task<CustomerServiceAiWorkReport?> GetWorkReportAsync(
        int selectedOrCompanyNetworkId,
        int reportId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        return await db.CustomerServiceAiWorkReports.AsNoTracking()
            .Include(r => r.AiAgent)
            .FirstOrDefaultAsync(r => r.Id == reportId && r.NetworkId == companyId, ct);
    }

    public string CurrentSoftPromptHint(NetworkCustomerServiceSettings? settings)
    {
        AiDutyDayRoster roster = CustomerServiceAiDutyRoster.BuildFromSettings(settings);
        AiDutySlot slot = CustomerServiceAiDutyRoster.GetCurrentSlot(roster);
        return CustomerServiceAiDutyRoster.SoftPromptHint(slot);
    }

    private static (DateTime fromLocal, DateTime toLocal) ResolvePeriodWindow(AiWorkReportPeriod period)
    {
        DateTime today = DateTime.Today;
        return period switch
        {
            AiWorkReportPeriod.Weekly => (today.AddDays(-6), today),
            AiWorkReportPeriod.Monthly => (today.AddDays(-29), today),
            _ => (today, today)
        };
    }

    private async Task NotifyManagersAsync(
        int companyNetworkId,
        string keyBase,
        string title,
        string message,
        CancellationToken ct)
    {
        HashSet<string> recipients = new(StringComparer.OrdinalIgnoreCase);
        string? managerUserId = await db.Networks.AsNoTracking()
            .Where(n => n.Id == companyNetworkId)
            .Select(n => n.ManagerUserId)
            .FirstOrDefaultAsync(ct);
        if (!string.IsNullOrWhiteSpace(managerUserId))
        {
            recipients.Add(managerUserId);
        }

        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(db, companyNetworkId);
        List<string> roleUserIds = await db.Users.AsNoTracking()
            .Where(u => u.NetworkId.HasValue && scope.Contains(u.NetworkId.Value))
            .Join(db.UserRoles.AsNoTracking(), u => u.Id, ur => ur.UserId, (u, ur) => new { u.Id, ur.RoleId })
            .Join(
                db.Roles.AsNoTracking().Where(r => r.Name == RoleNames.NetworkAdministrator),
                x => x.RoleId,
                r => r.Id,
                (x, _) => x.Id)
            .Distinct()
            .ToListAsync(ct);
        foreach (string uid in roleUserIds)
        {
            recipients.Add(uid);
        }

        if (recipients.Count == 0)
        {
            return;
        }

        DateTime now = AppClock.Now;
        foreach (string uid in recipients)
        {
            string key = Truncate($"{keyBase}:{uid}", 200);
            bool exists = await db.UserNotifications.AsNoTracking()
                .AnyAsync(n => n.Key == key, ct);
            if (exists)
            {
                continue;
            }

            db.UserNotifications.Add(new UserNotification
            {
                Key = key,
                UserId = uid,
                NetworkId = companyNetworkId,
                Type = NotificationType.CustomerServiceAiSlackAlert,
                Title = Truncate(title, 200),
                Message = Truncate(message, 1000),
                CreatedAt = now,
                IsRead = false
            });
        }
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
