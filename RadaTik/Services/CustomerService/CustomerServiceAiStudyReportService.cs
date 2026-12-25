using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceAiStudyReportService(ApplicationDbContext db) : ICustomerServiceAiStudyReportService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public async Task<CustomerServiceAiStudyReport> CreateFromOperationalDataAsync(
        CreateStudyReportCommand command,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(command.NetworkId, ct);
        (DateTime fromUtc, DateTime toUtc) = ResolveWindow(command.Period);
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(db, companyId);

        List<NetworkCustomerServiceAiAgent> agents = await db.NetworkCustomerServiceAiAgents.AsNoTracking()
            .Where(a => a.NetworkId == companyId && a.Role != CustomerServiceAiAgentRole.InternalCopilot)
            .OrderBy(a => a.SortOrder)
            .ThenBy(a => a.Id)
            .ToListAsync(ct);

        var messages = await (
            from m in db.CustomerServiceMessages.AsNoTracking()
            join c in db.CustomerServiceConversations.AsNoTracking() on m.ConversationId equals c.Id
            where m.Author == CustomerServiceMessageAuthor.Assistant
                  && m.AiAgentId != null
                  && m.CreatedAtUtc >= fromUtc
                  && m.CreatedAtUtc < toUtc
                  && scope.Contains(c.NetworkId)
            select new { m.AiAgentId, m.SuggestedAction }).ToListAsync(ct);

        var social = await db.CustomerServiceSocialPosts.AsNoTracking()
            .Where(p => p.NetworkId == companyId && p.CreatedAtUtc >= fromUtc && p.CreatedAtUtc < toUtc)
            .GroupBy(p => p.CreatedByAiAgentId)
            .Select(g => new { AgentId = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        Dictionary<int, int> socialByAgent = social
            .Where(x => x.AgentId.HasValue)
            .ToDictionary(x => x.AgentId!.Value, x => x.Count);

        var techReports = await db.CustomerServiceAiTechnicalReports.AsNoTracking()
            .Where(r => r.NetworkId == companyId && r.CreatedAtUtc >= fromUtc && r.CreatedAtUtc < toUtc)
            .GroupBy(r => r.CreatedByAiAgentId)
            .Select(g => new { AgentId = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        Dictionary<int, int> techByAgent = techReports
            .Where(x => x.AgentId.HasValue)
            .ToDictionary(x => x.AgentId!.Value, x => x.Count);

        var deptRows = new List<object>();
        var trainingHints = new List<object>();
        int sampleCount = messages.Count;

        foreach (IGrouping<CustomerServiceAiDepartment, NetworkCustomerServiceAiAgent> g in
                 CustomerServiceAiOrg.GroupAgents(agents))
        {
            var deptAgents = g.ToList();
            HashSet<int> ids = deptAgents.Select(a => a.Id).ToHashSet();
            var mine = messages.Where(m => m.AiAgentId.HasValue && ids.Contains(m.AiAgentId.Value)).ToList();
            int replies = mine.Count;
            int handoffs = mine.Count(m => string.Equals(m.SuggestedAction, "handoff", StringComparison.OrdinalIgnoreCase));
            int tickets = mine.Count(m => string.Equals(m.SuggestedAction, "create_ticket", StringComparison.OrdinalIgnoreCase));
            int posts = deptAgents.Sum(a => socialByAgent.GetValueOrDefault(a.Id));
            int tech = deptAgents.Sum(a => techByAgent.GetValueOrDefault(a.Id));
            int enabled = deptAgents.Count(a => a.IsEnabled);

            deptRows.Add(new
            {
                department = g.Key.ToString(),
                departmentLabel = CustomerServiceAiOrg.DepartmentLabelArabic(g.Key),
                agents = deptAgents.Count,
                enabledAgents = enabled,
                replies,
                handoffs,
                tickets,
                socialPosts = posts,
                technicalReports = tech,
                mission = CustomerServiceAiOrg.DepartmentMissionArabic(g.Key)
            });

            if (enabled > 0 && replies == 0 && posts == 0 && tech == 0)
            {
                trainingHints.Add(new
                {
                    department = CustomerServiceAiOrg.DepartmentLabelArabic(g.Key),
                    priority = "medium",
                    hint = "لا نشاط مسجّل في الفترة — مرّر سيناريو تدريب من صفحة «تدريب فريق AI» أو مكتب المدير."
                });
            }
            else if (handoffs > Math.Max(3, replies / 2))
            {
                trainingHints.Add(new
                {
                    department = CustomerServiceAiOrg.DepartmentLabelArabic(g.Key),
                    priority = "high",
                    hint = "نسبة التحويل البشري مرتفعة — راجع المعرفة والـ few-shot وقلّل الوعود خارج البطاقة."
                });
            }
            else if (replies > 0)
            {
                trainingHints.Add(new
                {
                    department = CustomerServiceAiOrg.DepartmentLabelArabic(g.Key),
                    priority = "low",
                    hint = "نشاط منتظم — حدّث بند معرفة واحد أسبوعياً من قرارات المدير الحقيقية."
                });
            }
        }

        // نشاط تشغيلي بشري داخل النظام (سجل التدقيق) — ليس تتبعاً خارج التطبيق
        var humanRows = await db.AuditLogs.AsNoTracking()
            .Where(a => a.NetworkId == companyId
                        && a.CreatedAt >= fromUtc.ToLocalTime()
                        && a.CreatedAt < toUtc.ToLocalTime())
            .GroupBy(a => new { a.UserName, a.Controller })
            .Select(g => new
            {
                userName = g.Key.UserName ?? "—",
                controller = g.Key.Controller ?? "—",
                actions = g.Count()
            })
            .OrderByDescending(x => x.actions)
            .Take(40)
            .ToListAsync(ct);

        sampleCount += humanRows.Sum(h => h.actions);

        string periodLabel = command.Period switch
        {
            AiStudyReportPeriod.Weekly => "أسبوعي",
            AiStudyReportPeriod.Monthly => "شهري (من أول الشهر)",
            AiStudyReportPeriod.AdHoc => "حسب الطلب",
            _ => "يومي"
        };

        string title = string.IsNullOrWhiteSpace(command.TitleOverride)
            ? $"تقرير دراسات {periodLabel} — {DateTime.Now:yyyy/MM/dd HH:mm}"
            : Truncate(command.TitleOverride.Trim(), 200);

        string summary = string.IsNullOrWhiteSpace(command.SummaryOverride)
            ? BuildDefaultSummary(periodLabel, deptRows.Count, humanRows.Count, trainingHints.Count, sampleCount)
            : Truncate(command.SummaryOverride.Trim(), 8000);

        var row = new CustomerServiceAiStudyReport
        {
            NetworkId = companyId,
            CreatedByAiAgentId = command.AiAgentId,
            ConversationId = command.ConversationId,
            Period = command.Period,
            Status = AiStudyReportStatus.Published,
            Title = title,
            SummaryArabic = summary,
            DepartmentsJson = JsonSerializer.Serialize(deptRows, JsonOpts),
            HumanActivityJson = JsonSerializer.Serialize(humanRows, JsonOpts),
            TrainingHintsJson = JsonSerializer.Serialize(trainingHints, JsonOpts),
            PeriodFromUtc = fromUtc,
            PeriodToUtc = toUtc,
            SampleCount = sampleCount,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.CustomerServiceAiStudyReports.Add(row);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<CustomerServiceAiStudyReport> EnsureMonthToDateAsync(
        int selectedOrCompanyNetworkId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        (DateTime monthStartUtc, _) = ResolveWindow(AiStudyReportPeriod.Monthly);

        CustomerServiceAiStudyReport? existing = await db.CustomerServiceAiStudyReports.AsNoTracking()
            .Where(r => r.NetworkId == companyId
                        && r.Period == AiStudyReportPeriod.Monthly
                        && r.PeriodFromUtc >= monthStartUtc.AddHours(-1)
                        && r.PeriodFromUtc < monthStartUtc.AddDays(2))
            .OrderByDescending(r => r.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        if (existing != null)
        {
            return existing;
        }

        return await CreateFromOperationalDataAsync(
            new CreateStudyReportCommand
            {
                NetworkId = companyId,
                Period = AiStudyReportPeriod.Monthly
            }, ct);
    }

    public async Task<IReadOnlyList<CustomerServiceAiStudyReport>> ListAsync(
        int selectedOrCompanyNetworkId,
        int take = 40,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        return await db.CustomerServiceAiStudyReports.AsNoTracking()
            .Where(r => r.NetworkId == companyId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Take(Math.Clamp(take, 1, 100))
            .ToListAsync(ct);
    }

    public async Task<CustomerServiceAiStudyReport?> GetAsync(
        int selectedOrCompanyNetworkId,
        int reportId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        return await db.CustomerServiceAiStudyReports.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reportId && r.NetworkId == companyId, ct);
    }

    private static (DateTime fromUtc, DateTime toUtc) ResolveWindow(AiStudyReportPeriod period)
    {
        DateTime toUtc = DateTime.UtcNow;
        return period switch
        {
            AiStudyReportPeriod.Weekly => (toUtc.AddDays(-7), toUtc),
            AiStudyReportPeriod.Monthly => (StartOfCurrentMonthUtc(), toUtc),
            AiStudyReportPeriod.AdHoc => (toUtc.AddHours(-12), toUtc),
            _ => (toUtc.AddHours(-24), toUtc)
        };
    }

    private static DateTime StartOfCurrentMonthUtc()
    {
        DateTime damascusNow = AppClock.Now;
        var monthStartLocal = new DateTime(damascusNow.Year, damascusNow.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(monthStartLocal, AppClock.Zone);
    }

    private static string BuildDefaultSummary(
        string periodLabel,
        int deptCount,
        int humanGroups,
        int hintCount,
        int samples)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"تقرير دراسات {periodLabel} مبني على النشاط التشغيلي داخل RadaTik فقط (محادثات AI، منشورات، تقارير تقنية، سجل تدقيق الشاشات).");
        sb.AppendLine("لا يشمل تتبعاً خارج النظام أو مفاتيح أو شاشات شخصية.");
        sb.AppendLine($"أقسام مغطاة: {deptCount} — مجموعات نشاط بشري: {humanGroups} — توصيات تدريب: {hintCount} — إجمالي عيّنات: {samples:N0}.");
        sb.AppendLine("المطلوب من المدرب: مرّر توصيات التدريب لرؤساء الأقسام عبر مكتب المدير، وحدّث بنود المعرفة عند الحاجة.");
        return Truncate(sb.ToString().Trim(), 8000);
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
