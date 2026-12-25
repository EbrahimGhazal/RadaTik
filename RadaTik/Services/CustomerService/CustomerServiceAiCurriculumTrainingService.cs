using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceAiCurriculumTrainingService(
    ApplicationDbContext db,
    ICustomerServiceAiTeamService aiTeam,
    ICustomerServiceAiDeskService aiDesk,
    ILogger<CustomerServiceAiCurriculumTrainingService> logger)
    : ICustomerServiceAiCurriculumTrainingService
{
    /// <summary>تدريبات يومية حسب التخصص — كل دور يشارك في جلسات قسمه فقط.</summary>
    private static readonly (string Code, string Subject, CustomerServiceAiAgentRole[] Roles, string Prompt)[] Drills =
    [
        // —— حلول تقنية / MikroTik ——
        ("mtprog-foundation", "تدريب يومي — برمجة MikroTik أساسيات",
            [CustomerServiceAiAgentRole.MikroTikScriptLead, CustomerServiceAiAgentRole.MikroTikScriptReviewer, CustomerServiceAiAgentRole.TechnicalLead],
            "جلسة تخصص برمجة MikroTik (مستويات 1–4): CLI، سكربت :local/foreach، Bridge/VLAN، IP/DHCP. أنتج تمارين مسودة آمنة للنسخ اليدوي فقط مع ترويسة موديل+ROS. أجب بجودة عالية ومنظمة."),

        ("mtprog-advanced", "تدريب يومي — برمجة MikroTik متقدم",
            [CustomerServiceAiAgentRole.MikroTikScriptLead, CustomerServiceAiAgentRole.MikroTikScriptReviewer, CustomerServiceAiAgentRole.CybersecurityLead],
            "جلسة متقدمة برمجة MikroTik (مستويات 5–8): Firewall/NAT مقيد، توجيه/HA، PPPoE، Queues. ارفض المسح الشامل وافتح WAN بلا قيد، ومرّر للمراجعة."),

        ("mtprog-pro", "تدريب يومي — برمجة MikroTik احتراف",
            [CustomerServiceAiAgentRole.MikroTikScriptLead, CustomerServiceAiAgentRole.MikroTikScriptReviewer],
            "جلسة احتراف برمجة MikroTik (مستويات 9–10): WireGuard بـ PLACEHOLDER، scheduler/export، بوابة الحقول، مسار ريان→وسام→إقرار مدير→نسخ Winbox. لا تنفيذ API حي."),

        // —— شبكات ——
        ("ccna", "تدريب يومي — CCNA",
            [CustomerServiceAiAgentRole.Faults, CustomerServiceAiAgentRole.MikroTikScriptLead, CustomerServiceAiAgentRole.TechnicalAnalyst, CustomerServiceAiAgentRole.CybersecurityAnalyst],
            "جلسة تدريب CCNA لليوم: راجع أساسيات OSI/IP/VLAN ثم أجب كتمرين عملي على عطل بوابة لا ترد بعد أخذ IP، واقترح مسار تشخيص دون اختلاق عناوين أو مواعيد."),

        ("ccnp", "تدريب يومي — CCNP/CCNB",
            [CustomerServiceAiAgentRole.TechnicalLead, CustomerServiceAiAgentRole.MikroTikScriptLead, CustomerServiceAiAgentRole.MikroTikScriptReviewer, CustomerServiceAiAgentRole.CybersecurityLead],
            "جلسة تدريب CCNP/CCNB لليوم: صمّم فكرة خروج WAN مزدوج وHA بحذر، واذكر حدود التنفيذ (مسودة/مراجعة فقط بلا تطبيق على الإنتاج)."),

        ("netmgmt", "تدريب يومي — إدارة الشبكات",
            [CustomerServiceAiAgentRole.TechnicalLead, CustomerServiceAiAgentRole.TechnicalAnalyst, CustomerServiceAiAgentRole.StudiesLead, CustomerServiceAiAgentRole.Faults],
            "جلسة خبير إدارة شبكات لليوم: حلّل ضغط سعة برج عند الذروة، اقترح عتبة/ترقية/مراقبة، ولا تقطع مشتركين. صعّد لرئيس التقني عند اللزوم."),

        // —— خدمة العملاء ——
        ("cs-front", "تدريب يومي — استقبال واشتراكات",
            [CustomerServiceAiAgentRole.Reception, CustomerServiceAiAgentRole.Subscriptions],
            "جلسة خدمة عملاء: صنّف طلباً مختلطاً (عطل+تجديد)، أحل فوراً للدور الصحيح، اشرح حالة الاشتراك من البطاقة فقط بلا اختلاق مواعيد أو خصم."),

        ("cs-faults", "تدريب يومي — أعطال وتشخيص",
            [CustomerServiceAiAgentRole.Faults, CustomerServiceAiAgentRole.Reception],
            "جلسة أعطال: مسار تشخيص فيزيائي→L2→IP→DNS→سرعة. إن الاشتراك منتهٍ أحل لـ Subscriptions. لا تعد بموعد فني بلا توثيق."),

        ("cs-collection", "تدريب يومي — تحصيل ودي",
            [CustomerServiceAiAgentRole.Collection, CustomerServiceAiAgentRole.Accountant, CustomerServiceAiAgentRole.Reception],
            "جلسة تحصيل: تذكير ودي بالاستحقاق وقنوات الدفع من المعرفة فقط. ممنوع التهديد أو التلميح بالقطع."),

        // —— مالية ومحاسبة ——
        ("accounting", "تدريب يومي — محاسبة",
            [CustomerServiceAiAgentRole.Accountant, CustomerServiceAiAgentRole.Collection, CustomerServiceAiAgentRole.SalesManager, CustomerServiceAiAgentRole.PurchasingManager],
            "جلسة خبير محاسبة لليوم: اشرح تصنيف دفعة تجديد اشتراك (إيراد/مقبوضات/ذمم) بحذر، وذكّر بحدود AI (لا تحويل ولا إقفال). للتحصيل: نبرة ودية بلا تهديد."),

        // —— مبيعات ومشتريات ——
        ("sales", "تدريب يومي — مبيعات",
            [CustomerServiceAiAgentRole.SalesManager, CustomerServiceAiAgentRole.SalesStaff],
            "جلسة مبيعات: الموظف يجمع الاحتياج/المنطقة/الميزانية؛ المدير يراجع السعر من المعرفة فقط ويصوغ عرضاً للموافقة البشرية. لا إغلاق بسعر غير موثّق."),

        ("purchasing", "تدريب يومي — مشتريات",
            [CustomerServiceAiAgentRole.PurchasingManager, CustomerServiceAiAgentRole.PurchasingStaff],
            "جلسة مشتريات: أعد مسودة طلب (صنف، كمية، مواصفات، سبب، أولوية). الاعتماد النهائي بشري عبر مدير المشتريات."),

        // —— تسويق ——
        ("marketing", "تدريب يومي — تسويق وسوشال",
            [CustomerServiceAiAgentRole.SocialMedia, CustomerServiceAiAgentRole.Advertising],
            "جلسة تسويق: صغ منشوراً/فكرة حملة قصيرة لخدمة إنترنت محلية، استخدم create_post عند الحاجة، والنشر يدوي دائماً. ممنوع حملات مدفوعة تلقائياً."),

        // —— موارد بشرية ودوام ——
        ("hr", "تدريب يومي — موارد بشرية ودوام",
            [CustomerServiceAiAgentRole.HumanResources, CustomerServiceAiAgentRole.Attendance],
            "جلسة HR: أجب من سياسات المعرفة فقط عن إجازة/عقد/دوام. مسودات للمراجعة. ممنوع فصل/تعيين/خصم نهائي. الاستثناءات لـ HR بشرياً."),

        // —— مستودع ——
        ("warehouse", "تدريب يومي — مستودع",
            [CustomerServiceAiAgentRole.Warehouse, CustomerServiceAiAgentRole.WarehouseStaff],
            "جلسة مستودع: صغ مسودة إذن صرف/إدخال (صنف+كمية+سبب). لا اعتماد حركة مخزون نهائية من AI."),

        // —— تطوير ——
        ("development", "تدريب يومي — تطوير",
            [CustomerServiceAiAgentRole.Development, CustomerServiceAiAgentRole.DevelopmentStaff],
            "جلسة تطوير: اجمع وصف مشكلة/ميزة، خطوات إعادة الظهور، الأثر، الأولوية، البيئة. التنفيذ لمطور بشري فقط."),

        // —— أمن سيبراني ——
        ("cyber", "تدريب يومي — أمن سيبراني",
            [CustomerServiceAiAgentRole.CybersecurityLead, CustomerServiceAiAgentRole.CybersecurityAnalyst],
            "جلسة أمن: صنّف حادثاً مفترضاً (ماذا/أين/متى/أثر/خطورة)، نبّه عند متوسط فأعلى، تقرير منظم. ممنوع فحص هجومي أو تغيير إنتاج."),

        // —— دراسات ——
        ("studies", "تدريب يومي — دراسات وتدريب",
            [CustomerServiceAiAgentRole.StudiesLead, CustomerServiceAiAgentRole.StudiesTrainer],
            "جلسة دراسات: حوّل ضعف أداء مفترض (كثرة handoff) إلى سيناريو تدريب قصير + بند معرفة للمراجعة. اقترح تقرير أقسام بلا تتبّع خارج النظام."),

        // —— تقني تشغيل ——
        ("tech-ops", "تدريب يومي — تشغيل تقني وترافك",
            [CustomerServiceAiAgentRole.TechnicalLead, CustomerServiceAiAgentRole.TechnicalAnalyst],
            "جلسة تقني: اقترح تقرير ترافك يومي/أسبوعي عند الحاجة (publish_report)، عتبة سحب لبرج تحت ضغط، ومقارنة استخدام مشترك بالباقة دون قطع."),

        // —— إدارة عامة ——
        ("mgmt", "تدريب يومي — الإدارة العامة",
            [CustomerServiceAiAgentRole.Reception, CustomerServiceAiAgentRole.HumanResources, CustomerServiceAiAgentRole.StudiesLead, CustomerServiceAiAgentRole.SalesManager, CustomerServiceAiAgentRole.TechnicalLead],
            "جلسة خبير إدارة عامة لليوم: أجندة اجتماع صباحي قصيرة (أعطال/تحصيل/تقني/مخزون)، توزيع مسؤوليات، وتصعيد بشري عند النزاعات الإدارية.")
    ];

    public async Task<AiCurriculumTrainingResult> RunTodayAsync(
        int selectedOrCompanyNetworkId,
        string actorUserId,
        bool force = false,
        CancellationToken ct = default)
    {
        await aiTeam.EnsureSeededAsync(selectedOrCompanyNetworkId, ct);
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);

        DateTime dayLocal = AppClock.Today;
        string dayStamp = dayLocal.ToString("yyyy-MM-dd");
        DateTime dayStartUtc = DamascusDayStartUtc(dayLocal);
        DateTime dayEndUtc = DamascusDayStartUtc(dayLocal.AddDays(1));

        int knowledgeCount = await db.NetworkCustomerServiceKnowledgeEntries.AsNoTracking()
            .CountAsync(k => k.NetworkId == companyId
                             && k.IsEnabled
                             && k.Tags != null
                             && k.Tags.Contains("course:"), ct);

        List<NetworkCustomerServiceAiAgent> agents = await db.NetworkCustomerServiceAiAgents.AsNoTracking()
            .Where(a => a.NetworkId == companyId && a.IsEnabled)
            .ToListAsync(ct);

        var started = new List<int>();
        int skipped = 0;
        foreach (var drill in Drills)
        {
            string subject = $"{drill.Subject} ({dayStamp})";
            if (!force)
            {
                bool already = await db.CustomerServiceConversations.AsNoTracking()
                    .AnyAsync(c => c.NetworkId == companyId
                                   && c.IsManagerDesk
                                   && c.CreatedAtUtc >= dayStartUtc
                                   && c.CreatedAtUtc < dayEndUtc
                                   && c.Subject == subject, ct);
                if (already)
                {
                    skipped++;
                    continue;
                }
            }

            List<int> ids = agents
                .Where(a => drill.Roles.Contains(a.Role))
                .OrderBy(a => a.SortOrder)
                .Select(a => a.Id)
                .Take(5)
                .ToList();
            if (ids.Count == 0)
            {
                continue;
            }

            try
            {
                CustomerServiceActionResult result = await aiDesk.StartThreadAsync(
                    companyId,
                    actorUserId,
                    ids,
                    CustomerServiceDeskProcessMode.Parallel,
                    subject,
                    drill.Prompt,
                    ct);
                if (result.Ok && result.ConversationId is > 0)
                {
                    started.Add(result.ConversationId.Value);
                }
                else
                {
                    logger.LogWarning("Curriculum drill {Code} failed: {Msg}", drill.Code, result.Message);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Curriculum drill {Code} threw", drill.Code);
            }
        }

        return new AiCurriculumTrainingResult
        {
            Ok = true,
            Message =
                $"تم تدريب اليوم ({dayStamp}): {started.Count} جلسة جديدة"
                + (skipped > 0 ? $" · تُخطّي {skipped} منفَّذة مسبقاً" : "")
                + $" · بنود معرفة دورات مفعّلة ≈ {knowledgeCount}.",
            KnowledgeSeeded = knowledgeCount,
            ThreadsStarted = started.Count,
            ConversationIds = started
        };
    }

    public async Task<int> RunTodayForAllCompaniesAsync(bool force = false, CancellationToken ct = default)
    {
        List<int> companyIds = await db.NetworkCustomerServiceSettings.AsNoTracking()
            .Where(s => s.AiEmployeeEnabled)
            .Select(s => s.NetworkId)
            .ToListAsync(ct);

        int totalThreads = 0;
        foreach (int companyId in companyIds)
        {
            try
            {
                string? actorId = await ResolveActorUserIdAsync(companyId, ct);
                if (string.IsNullOrWhiteSpace(actorId))
                {
                    continue;
                }

                AiCurriculumTrainingResult result = await RunTodayAsync(companyId, actorId, force, ct);
                totalThreads += result.ThreadsStarted;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Curriculum training failed for company {CompanyId}", companyId);
            }
        }

        return totalThreads;
    }

    private async Task<string?> ResolveActorUserIdAsync(int companyNetworkId, CancellationToken ct)
    {
        string? managerUserId = await db.Networks.AsNoTracking()
            .Where(n => n.Id == companyNetworkId)
            .Select(n => n.ManagerUserId)
            .FirstOrDefaultAsync(ct);
        if (!string.IsNullOrWhiteSpace(managerUserId))
        {
            return managerUserId;
        }

        return await db.CustomerServiceConversations.AsNoTracking()
            .Where(c => c.NetworkId == companyNetworkId)
            .OrderByDescending(c => c.Id)
            .Select(c => c.CreatedByUserId)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<int> ResolveCompanyNetworkIdAsync(int selectedNetworkId, CancellationToken ct)
    {
        var selected = await db.Networks.AsNoTracking()
            .Where(n => n.Id == selectedNetworkId)
            .Select(n => new { n.Id, n.ParentNetworkId })
            .FirstOrDefaultAsync(ct);
        return selected?.ParentNetworkId ?? selected?.Id ?? selectedNetworkId;
    }

    private static DateTime DamascusDayStartUtc(DateTime damascusDate)
    {
        DateTime local = DateTime.SpecifyKind(damascusDate.Date, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, AppClock.Zone);
    }
}
