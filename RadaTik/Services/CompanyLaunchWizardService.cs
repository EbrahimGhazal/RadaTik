using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Security;
using RadaTik.ViewModels.Onboarding;
using CompanySettingsEntity = RadaTik.Models.Business.CompanySettings;

namespace RadaTik.Services;

public interface ICompanyLaunchWizardService
{
    Task<CompanyLaunchWizardViewModel?> GetAsync(
        string userId,
        int networkId,
        CancellationToken cancellationToken = default);

    Task<bool> SkipStepAsync(
        int companyNetworkId,
        string stepKey,
        CancellationToken cancellationToken = default);

    Task<bool> AcknowledgeFinanceAsync(
        int companyNetworkId,
        CancellationToken cancellationToken = default);

    Task<bool> DismissAsync(string userId, CancellationToken cancellationToken = default);

    Task<bool> HasIncompleteRequiredAsync(
        int companyNetworkId,
        string userId,
        CancellationToken cancellationToken = default);
}

public sealed class CompanyLaunchWizardService(
    ApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    ICompanyWalletOnboardingFundingService fundingService,
    ICompanyAccountingService accountingService) : ICompanyLaunchWizardService
{
    /// <summary>كل خطوات ما بعد البوابات اختيارية ويمكن تخطيها أو إخفاء المعالج بالكامل.</summary>
    private static readonly HashSet<string> SkippableKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        CompanyLaunchStepKeys.Settings,
        CompanyLaunchStepKeys.Finance,
        CompanyLaunchStepKeys.Capital,
        CompanyLaunchStepKeys.Towers,
        CompanyLaunchStepKeys.Profiles,
        CompanyLaunchStepKeys.Warehouse,
        CompanyLaunchStepKeys.Coverage,
        CompanyLaunchStepKeys.Employees,
        CompanyLaunchStepKeys.Subscriber
    };

    private static readonly HashSet<string> PersistableProgressKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        CompanyLaunchStepKeys.Settings,
        CompanyLaunchStepKeys.Finance,
        CompanyLaunchStepKeys.Capital,
        CompanyLaunchStepKeys.Towers,
        CompanyLaunchStepKeys.Profiles,
        CompanyLaunchStepKeys.Warehouse,
        CompanyLaunchStepKeys.Coverage,
        CompanyLaunchStepKeys.Employees,
        CompanyLaunchStepKeys.Subscriber
    };

    public async Task<CompanyLaunchWizardViewModel?> GetAsync(
        string userId,
        int networkId,
        CancellationToken cancellationToken = default)
    {
        ApplicationUser? user = await context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user == null)
        {
            return null;
        }

        Network? network = await context.Networks
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == networkId, cancellationToken);
        if (network == null)
        {
            return null;
        }

        int companyNetworkId = network.ParentNetworkId ?? networkId;
        HashSet<string> skipped = await LoadSkippedAsync(companyNetworkId, cancellationToken);

        CompanyWalletOnboardingFundingStatus funding =
            await fundingService.EvaluateAsync(companyNetworkId, cancellationToken);

        bool companySettingsDone = await context.CompanySettings
            .AsNoTracking()
            .AnyAsync(s => s.CompanyNetworkId == companyNetworkId && s.SetupCompleted, cancellationToken);

        bool hasOpeningCapitalPosted = await accountingService.HasOpeningCapitalAsync(companyNetworkId, cancellationToken);

        bool hasChart = await context.ChartOfAccounts
            .AsNoTracking()
            .AnyAsync(a => a.CompanyNetworkId == companyNetworkId, cancellationToken);

        // Profiles/clients/towers may live on the selected network; also cover child networks under the company.
        List<int> scopeNetworkIds = await context.Networks.AsNoTracking()
            .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
            .Select(n => n.Id)
            .ToListAsync(cancellationToken);
        if (!scopeNetworkIds.Contains(networkId))
        {
            scopeNetworkIds.Add(networkId);
        }

        bool hasTower = await context.MikroTikServers
            .AsNoTracking()
            .AnyAsync(s => s.NetworkId.HasValue && scopeNetworkIds.Contains(s.NetworkId.Value), cancellationToken);

        // شركات قديمة تجاوزت مرحلة الأبراج قبل إضافة قيد رأس المال لا تُجبر عليه.
        bool hasOpeningCapital = hasOpeningCapitalPosted || (companySettingsDone && hasTower);
        bool financeAcknowledged = skipped.Contains(CompanyLaunchStepKeys.Finance)
            || (companySettingsDone && hasTower && hasChart);

        bool hasProfile = await context.Profiles
            .AsNoTracking()
            .AnyAsync(p => p.NetworkId.HasValue && scopeNetworkIds.Contains(p.NetworkId.Value) && p.IsActive, cancellationToken);

        bool hasWarehouseItem = await context.WarehouseItems
            .AsNoTracking()
            .AnyAsync(i => i.CompanyNetworkId == companyNetworkId, cancellationToken);
        bool hasPurchaseInvoice = await context.MaterialPurchaseInvoices
            .AsNoTracking()
            .AnyAsync(i => i.CompanyNetworkId == companyNetworkId, cancellationToken);
        bool hasWarehouse = hasWarehouseItem || hasPurchaseInvoice;

        bool hasCoverage = await context.Sectors.AsNoTracking()
                .AnyAsync(s => s.NetworkId.HasValue && scopeNetworkIds.Contains(s.NetworkId.Value), cancellationToken)
            || await context.Receivers.AsNoTracking()
                .AnyAsync(r => r.NetworkId.HasValue && scopeNetworkIds.Contains(r.NetworkId.Value), cancellationToken);

        bool hasEmployee = await HasCompanyEmployeeAsync(scopeNetworkIds, cancellationToken);

        bool hasClient = await context.Clients
            .AsNoTracking()
            .AnyAsync(c => c.NetworkId.HasValue && scopeNetworkIds.Contains(c.NetworkId.Value), cancellationToken);

        bool passwordOk = !user.MustChangePassword;
        bool hasCompany = user.NetworkId.HasValue;

        List<CompanyLaunchWizardStep> steps =
        [
            Step(CompanyLaunchStepKeys.Password, "كلمة المرور", "تعيين كلمة مرور قوية عند أول دخول.",
                "/networkManager/setup/requiredPassword", "تعيين كلمة المرور",
                passwordOk, false, CompanyLaunchStepKind.Gate),
            Step(CompanyLaunchStepKeys.Company, "إنشاء الشركة", "بيانات الشبكة الرئيسية للشركة.",
                "/networkManager/Network/Create", "إنشاء الشركة",
                hasCompany, false, CompanyLaunchStepKind.Gate),
            Step(CompanyLaunchStepKeys.Wallet, "تغذية المحفظة", "شحن محفظة المنصة بحد أدنى يساوي سعر إنشاء الشركة.",
                "/networkManager/wallet/topup", "تغذية المحفظة",
                !funding.RequiresFundingGate, false, CompanyLaunchStepKind.Gate),
            Step(CompanyLaunchStepKeys.Settings, "الملكية والشركاء", "الملكية، الحصص، عمولة التوزيع والزكاة.",
                companySettingsDone ? "/networkManager/companySettings" : "/networkManager/companySettings/setup",
                companySettingsDone ? "مراجعة الإعدادات" : "متابعة التهيئة",
                companySettingsDone,
                skipped.Contains(CompanyLaunchStepKeys.Settings) && !companySettingsDone,
                CompanyLaunchStepKind.Recommended),
            Step(CompanyLaunchStepKeys.Finance, "النظام المالي", "دليل الحسابات والصندوق مقابل محفظة المنصة.",
                "/networkManager/launch/finance", "مراجعة النظام المالي",
                hasChart && financeAcknowledged,
                skipped.Contains(CompanyLaunchStepKeys.Finance) && !(hasChart && financeAcknowledged),
                CompanyLaunchStepKind.Recommended),
            Step(CompanyLaunchStepKeys.Capital, "قيد رأس المال", "قيد افتتاحي: مدين الصندوق أو المحفظة — دائن رأس المال.",
                "/networkManager/launch/capital", "تسجيل رأس المال",
                hasOpeningCapital,
                skipped.Contains(CompanyLaunchStepKeys.Capital) && !hasOpeningCapital,
                CompanyLaunchStepKind.Recommended),
            Step(CompanyLaunchStepKeys.Towers, "الأبراج", "إضافة سيرفر MikroTik (برج) واحد على الأقل.",
                "/networkManager/MikroTikServers/Create", "إضافة برج",
                hasTower,
                skipped.Contains(CompanyLaunchStepKeys.Towers) && !hasTower,
                CompanyLaunchStepKind.Recommended),
            Step(CompanyLaunchStepKeys.Profiles, "باقات السرعة", "إنشاء باقة نشطة وربطها بالبرج.",
                "/networkManager/Profile/Create", "إنشاء باقة",
                hasProfile,
                skipped.Contains(CompanyLaunchStepKeys.Profiles) && !hasProfile,
                CompanyLaunchStepKind.Recommended),
            Step(CompanyLaunchStepKeys.Warehouse, "المستودع والمواد", "إضافة أصناف أو فاتورة شراء مواد.",
                "/networkManager/Warehouse", "فتح المستودع",
                hasWarehouse, skipped.Contains(CompanyLaunchStepKeys.Warehouse) && !hasWarehouse, CompanyLaunchStepKind.Recommended),
            Step(CompanyLaunchStepKeys.Coverage, "تغطية لاسلكية", "مرسل (قطاع) أو مستقبل لتنظيم التغطية.",
                hasCoverage ? "/networkManager/Receiver/Create" : "/networkManager/Sector/Create",
                "إضافة تغطية",
                hasCoverage, skipped.Contains(CompanyLaunchStepKeys.Coverage) && !hasCoverage, CompanyLaunchStepKind.Optional),
            Step(CompanyLaunchStepKeys.Employees, "الموظفون", "إضافة موظف بصلاحيات وقسم مناسب.",
                "/networkManager/Users/Employee/addnewEmployee", "إضافة موظف",
                hasEmployee, skipped.Contains(CompanyLaunchStepKeys.Employees) && !hasEmployee, CompanyLaunchStepKind.Recommended),
            Step(CompanyLaunchStepKeys.Subscriber, "أول مشترك", "تجربة مسار إضافة مشترك عبر المعالج.",
                "/networkManager/Clients/wizard", "معالج المشترك",
                hasClient, skipped.Contains(CompanyLaunchStepKeys.Subscriber) && !hasClient, CompanyLaunchStepKind.Recommended),
        ];

        CompanyLaunchWizardStep? current = steps.FirstOrDefault(s => !s.CountsAsDone);
        if (current != null)
        {
            int idx = steps.FindIndex(s => s.Key == current.Key);
            steps[idx] = CloneWithCurrent(current, isCurrent: true);
        }
        else
        {
            steps.Add(Step(
                CompanyLaunchStepKeys.Done,
                "اكتملت التهيئة",
                "يمكنك متابعة العمل من لوحة التحكم.",
                "/networkManager/dashboard",
                "لوحة التحكم",
                true,
                false,
                CompanyLaunchStepKind.Optional,
                isCurrent: true));
        }

        // المعالج اختياري بالكامل بعد بوابات كلمة المرور/الشركة/المحفظة — التقدم على الخطوات الإرشادية.
        List<CompanyLaunchWizardStep> guided = steps
            .Where(s => s.Kind != CompanyLaunchStepKind.Gate)
            .ToList();
        int totalGuided = guided.Count;
        int completedGuided = guided.Count(s => s.CountsAsDone);
        int progress = totalGuided == 0
            ? 100
            : (int)Math.Round(completedGuided * 100.0 / totalGuided);

        return new CompanyLaunchWizardViewModel
        {
            Title = "تهيئة الشركة — اختيارية",
            Subtitle = "دليل إرشادي مرتّب يمكنك تخطيه أو إخفاءه في أي وقت. لا يمنع استخدام النظام.",
            Steps = steps,
            CurrentStepKey = current?.Key ?? CompanyLaunchStepKeys.Done,
            IsDismissed = user.OnboardingCompanyDismissedAt.HasValue,
            AllRequiredComplete = true,
            AllComplete = guided.All(s => s.CountsAsDone),
            CompletedRequired = completedGuided,
            TotalRequired = totalGuided,
            ProgressPercent = progress
        };
    }

    public async Task<bool> SkipStepAsync(
        int companyNetworkId,
        string stepKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(stepKey) || !SkippableKeys.Contains(stepKey))
        {
            return false;
        }

        return await PersistProgressKeyAsync(companyNetworkId, stepKey, cancellationToken);
    }

    public async Task<bool> AcknowledgeFinanceAsync(
        int companyNetworkId,
        CancellationToken cancellationToken = default) =>
        await PersistProgressKeyAsync(companyNetworkId, CompanyLaunchStepKeys.Finance, cancellationToken);

    private async Task<bool> PersistProgressKeyAsync(
        int companyNetworkId,
        string stepKey,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(stepKey) || !PersistableProgressKeys.Contains(stepKey))
        {
            return false;
        }

        CompanySettingsEntity? settings = await context.CompanySettings
            .FirstOrDefaultAsync(s => s.CompanyNetworkId == companyNetworkId, cancellationToken);
        if (settings == null)
        {
            settings = new CompanySettingsEntity
            {
                CompanyNetworkId = companyNetworkId,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
            context.CompanySettings.Add(settings);
        }

        HashSet<string> skipped = ParseSkipped(settings.LaunchWizardSkippedSteps);
        if (!skipped.Add(stepKey.Trim().ToLowerInvariant()))
        {
            return true;
        }

        settings.LaunchWizardSkippedSteps = string.Join(',', skipped.OrderBy(x => x));
        settings.UpdatedAtUtc = DateTime.UtcNow;
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DismissAsync(string userId, CancellationToken cancellationToken = default)
    {
        ApplicationUser? user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user == null)
        {
            return false;
        }

        user.OnboardingCompanyDismissedAt = DateTime.UtcNow;
        user.LastUpdated = DateTime.Now;
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> HasIncompleteRequiredAsync(
        int companyNetworkId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        // المعالج اختياري — لا يُعد نقص خطواته نقصاً إلزامياً يحظر أو يفرض تنبيهاً قسرياً.
        _ = companyNetworkId;
        _ = userId;
        _ = cancellationToken;
        return false;
    }

    private async Task<HashSet<string>> LoadSkippedAsync(int companyNetworkId, CancellationToken ct)
    {
        string? raw = await context.CompanySettings.AsNoTracking()
            .Where(s => s.CompanyNetworkId == companyNetworkId)
            .Select(s => s.LaunchWizardSkippedSteps)
            .FirstOrDefaultAsync(ct);
        return ParseSkipped(raw);
    }

    private static HashSet<string> ParseSkipped(string? raw)
    {
        HashSet<string> set = new(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return set;
        }

        foreach (string part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            set.Add(part.ToLowerInvariant());
        }

        return set;
    }

    private async Task<bool> HasCompanyEmployeeAsync(IReadOnlyList<int> networkIds, CancellationToken ct)
    {
        List<ApplicationUser> candidates = await context.Users.AsNoTracking()
            .Where(u => u.NetworkId.HasValue && networkIds.Contains(u.NetworkId.Value) && u.IsActive)
            .ToListAsync(ct);

        foreach (ApplicationUser candidate in candidates)
        {
            if (await userManager.IsInRoleAsync(candidate, RoleNames.CompanyEmployee)
                || await userManager.IsInRoleAsync(candidate, RoleNames.EmployeeLegacy))
            {
                return true;
            }
        }

        return false;
    }

    private static CompanyLaunchWizardStep Step(
        string key,
        string title,
        string description,
        string actionUrl,
        string actionLabel,
        bool completed,
        bool skipped,
        CompanyLaunchStepKind kind,
        bool isCurrent = false) =>
        new()
        {
            Key = key,
            Title = title,
            Description = description,
            ActionUrl = actionUrl,
            ActionLabel = actionLabel,
            IsCompleted = completed,
            IsSkipped = skipped && !completed,
            Kind = kind,
            IsCurrent = isCurrent
        };

    private static CompanyLaunchWizardStep CloneWithCurrent(CompanyLaunchWizardStep step, bool isCurrent) =>
        new()
        {
            Key = step.Key,
            Title = step.Title,
            Description = step.Description,
            ActionUrl = step.ActionUrl,
            ActionLabel = step.ActionLabel,
            IsCompleted = step.IsCompleted,
            IsSkipped = step.IsSkipped,
            Kind = step.Kind,
            IsCurrent = isCurrent
        };
}
