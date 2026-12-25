using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Security;

namespace RadaTik.Services.CompanySettings;

/// <summary>
/// تهيئة واعتماد سياسة الشركة المالية فقط (ملكية، شركاء، نسب، عمولة توزيع، زكاة).
/// لا يغطي العمليات الثانوية مثل المشتركين أو الفواتير أو الرواتب اليومية — تلك تبقى مساراتها المعتادة بلا موافقة جماعية.
/// </summary>
public sealed class CompanySettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICompanyAccountingService _accounting;

    public CompanySettingsService(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        ICompanyAccountingService accounting)
    {
        _context = context;
        _userManager = userManager;
        _accounting = accounting;
    }

    /// <summary>
    /// تاريخ إطلاق خدمة تهيئة إعدادات الشركة. الشركات الأقدم تُفعَّل تلقائياً بملكية فردية.
    /// </summary>
    public static readonly DateTime LegacyCompanySettingsCutoffUtc = new(2026, 10, 30, 0, 0, 0, DateTimeKind.Utc);

    public async Task<bool> IsSetupCompletedAsync(int companyNetworkId, CancellationToken ct = default)
    {
        return await _context.CompanySettings.AsNoTracking()
            .AnyAsync(s => s.CompanyNetworkId == companyNetworkId && s.SetupCompleted, ct);
    }

    /// <summary>
    /// يفعّل إعدادات الشركة للشركات التي أُنشئت قبل إضافة الخدمة:
    /// ملكية فردية + المالك الحالي بحصة 100% + SetupCompleted، دون إجبار معالج التهيئة.
    /// </summary>
    public async Task<int> BackfillLegacyCompaniesAsync(CancellationToken ct = default)
    {
        List<Network> companies = await _context.Networks
            .Where(n => n.ParentNetworkId == null)
            .ToListAsync(ct);

        HashSet<int> completedIds = (await _context.CompanySettings.AsNoTracking()
            .Where(s => s.SetupCompleted)
            .Select(s => s.CompanyNetworkId)
            .ToListAsync(ct)).ToHashSet();

        int activated = 0;
        foreach (Network company in companies)
        {
            if (completedIds.Contains(company.Id))
            {
                continue;
            }

            if (!await IsLegacyCompanyNeedingActivationAsync(company, ct))
            {
                continue;
            }

            if (await ActivateLegacyCompanyAsync(company.Id, ct))
            {
                activated++;
                completedIds.Add(company.Id);
            }
        }

        return activated;
    }

    private async Task<bool> IsLegacyCompanyNeedingActivationAsync(Network company, CancellationToken ct)
    {
        DateTime createdUtc = company.CreationDate.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(company.CreationDate, DateTimeKind.Local).ToUniversalTime()
            : company.CreationDate.ToUniversalTime();

        if (createdUtc < LegacyCompanySettingsCutoffUtc)
        {
            return true;
        }

        // شركات أحدث لكن تعمل فعلياً قبل إكمال المعالج: فعّلها أيضاً حتى لا تُحجب.
        List<int> networkIds = await _context.Networks.AsNoTracking()
            .Where(n => n.Id == company.Id || n.ParentNetworkId == company.Id)
            .Select(n => n.Id)
            .ToListAsync(ct);

        bool hasClients = await _context.Clients.AsNoTracking()
            .AnyAsync(c => c.NetworkId.HasValue && networkIds.Contains(c.NetworkId.Value), ct);
        if (hasClients)
        {
            return true;
        }

        return await _context.MikroTikServers.AsNoTracking()
            .AnyAsync(s => s.NetworkId.HasValue && networkIds.Contains(s.NetworkId.Value), ct);
    }

    private async Task<bool> ActivateLegacyCompanyAsync(int companyNetworkId, CancellationToken ct)
    {
        ApplicationUser? founder = await ResolveCompanyFounderAsync(companyNetworkId, ct);
        if (founder == null)
        {
            return false;
        }

        List<CompanySettingsChangeRequest> pendingInitial = await _context.CompanySettingsChangeRequests
            .Where(r => r.CompanyNetworkId == companyNetworkId
                && r.Status == CompanySettingsChangeStatus.Pending
                && r.IsInitialSetup)
            .ToListAsync(ct);
        foreach (CompanySettingsChangeRequest request in pendingInitial)
        {
            request.Status = CompanySettingsChangeStatus.Cancelled;
            request.ResolvedAtUtc = DateTime.UtcNow;
        }

        CompanySettingsPayload payload = new()
        {
            OwnershipType = CompanyOwnershipType.Sole,
            DistributionFeePercent = 0,
            ZakatEnabledSyp = false,
            ZakatEnabledUsd = false,
            ZakatBasis = CompanyZakatBasis.PercentOfNetProfit,
            ZakatAmountOrRateSyp = 0,
            ZakatAmountOrRateUsd = 0,
            ZakatFrequency = CompanyZakatFrequency.Yearly,
            Partners =
            [
                new CompanyPartnerPayloadItem
                {
                    UserId = founder.Id,
                    DisplayName = founder.FullName ?? founder.UserName ?? "المالك",
                    SharePercent = 100,
                    IsFounder = true
                }
            ]
        };

        await ApplyPayloadAsync(companyNetworkId, founder.Id, payload, markSetupCompleted: true, ct);
        await _accounting.EnsureDefaultChartOfAccountsAsync(companyNetworkId, ct);
        return true;
    }

    private async Task<ApplicationUser?> ResolveCompanyFounderAsync(int companyNetworkId, CancellationToken ct)
    {
        List<int> networkIds = await _context.Networks.AsNoTracking()
            .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
            .Select(n => n.Id)
            .ToListAsync(ct);

        List<ApplicationUser> candidates = await _context.Users
            .Where(u => u.NetworkId.HasValue && networkIds.Contains(u.NetworkId.Value) && u.IsActive)
            .OrderBy(u => u.CreatedDate)
            .ToListAsync(ct);

        foreach (ApplicationUser user in candidates)
        {
            if (await _userManager.IsInRoleAsync(user, RoleNames.NetworkAdministrator))
            {
                return user;
            }
        }

        return candidates.FirstOrDefault();
    }

    public async Task<CompanySettingsSnapshot> GetSnapshotAsync(int companyNetworkId, CancellationToken ct = default)
    {
        Models.Business.CompanySettings settings = await EnsureSettingsRowAsync(companyNetworkId, ct);
        CompanyZakatPolicy zakat = await EnsureZakatRowAsync(companyNetworkId, ct);
        bool zakatDirty = zakat.Enabled && !zakat.EnabledSyp && !zakat.EnabledUsd;
        NormalizeLegacyZakat(zakat);
        if (zakatDirty)
        {
            await _context.SaveChangesAsync(ct);
        }

        List<CompanyPartner> partners = await _context.CompanyPartners
            .AsNoTracking()
            .Where(p => p.CompanyNetworkId == companyNetworkId && p.IsActive)
            .OrderByDescending(p => p.IsFounder)
            .ThenBy(p => p.DisplayName)
            .ToListAsync(ct);

        CompanySettingsChangeRequest? pending = await _context.CompanySettingsChangeRequests
            .AsNoTracking()
            .Include(r => r.Approvals)
            .Where(r => r.CompanyNetworkId == companyNetworkId && r.Status == CompanySettingsChangeStatus.Pending)
            .OrderByDescending(r => r.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        return new CompanySettingsSnapshot
        {
            Settings = settings,
            Zakat = zakat,
            Partners = partners,
            PendingChangeRequest = pending
        };
    }

    public async Task<int> CountPendingApprovalsForUserAsync(
        int companyNetworkId,
        string userId,
        CancellationToken ct = default)
    {
        return await (
            from a in _context.CompanySettingsChangeApprovals.AsNoTracking()
            join r in _context.CompanySettingsChangeRequests.AsNoTracking()
                on a.ChangeRequestId equals r.Id
            where a.CompanyNetworkId == companyNetworkId
                && a.PartnerUserId == userId
                && a.Decision == CompanySettingsApprovalDecision.Pending
                && r.Status == CompanySettingsChangeStatus.Pending
            select a.Id).CountAsync(ct);
    }

    public async Task<CompanySettingsSubmitResult> SubmitAsync(
        int companyNetworkId,
        string actorUserId,
        CompanySettingsPayload payload,
        bool isInitialSetup,
        CancellationToken ct = default)
    {
        string? validation = await ValidatePayloadAsync(companyNetworkId, actorUserId, payload, isInitialSetup, ct);
        if (validation != null)
        {
            return CompanySettingsSubmitResult.Fail(validation);
        }

        Models.Business.CompanySettings settings = await EnsureSettingsRowAsync(companyNetworkId, ct);
        if (isInitialSetup && settings.SetupCompleted)
        {
            return CompanySettingsSubmitResult.Fail("تمت تهيئة إعدادات الشركة مسبقاً.");
        }

        if (!isInitialSetup && !settings.SetupCompleted)
        {
            return CompanySettingsSubmitResult.Fail("أكمل التهيئة أولاً من شاشة تهيئة إعدادات الشركة.");
        }

        CompanySettingsChangeRequest? existingPending = await _context.CompanySettingsChangeRequests
            .FirstOrDefaultAsync(r =>
                r.CompanyNetworkId == companyNetworkId
                && r.Status == CompanySettingsChangeStatus.Pending, ct);
        if (existingPending != null)
        {
            return CompanySettingsSubmitResult.Fail(
                "يوجد طلب تعديل معلّق بانتظار موافقة الشركاء. أتمّه أو ارفضه قبل إرسال طلب جديد.");
        }

        bool requiresConsensus = RequiresConsensus(settings, payload, isInitialSetup);
        if (!requiresConsensus)
        {
            await ApplyPayloadAsync(companyNetworkId, actorUserId, payload, markSetupCompleted: true, ct);
            await _accounting.EnsureDefaultChartOfAccountsAsync(companyNetworkId, ct);
            return CompanySettingsSubmitResult.OkImmediate(
                "تم اعتماد إعدادات الشركة فوراً.",
                setupCompleted: true);
        }

        // Multi-partner: create change request; approvers = proposed partners (initial) or current active partners (edit).
        List<string> approverUserIds;
        if (isInitialSetup || settings.OwnershipType == CompanyOwnershipType.Sole)
        {
            approverUserIds = payload.Partners
                .Select(p => p.UserId)
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }
        else
        {
            approverUserIds = await _context.CompanyPartners
                .Where(p => p.CompanyNetworkId == companyNetworkId && p.IsActive)
                .Select(p => p.UserId)
                .ToListAsync(ct);
            if (approverUserIds.Count == 0)
            {
                approverUserIds = payload.Partners.Select(p => p.UserId).Distinct(StringComparer.Ordinal).ToList();
            }
        }

        if (approverUserIds.Count < 2)
        {
            return CompanySettingsSubmitResult.Fail("الموافقة الجماعية تتطلب شريكين على الأقل بحسابات دخول.");
        }

        string json = JsonSerializer.Serialize(payload, JsonOptions);
        CompanySettingsChangeRequest request = new()
        {
            CompanyNetworkId = companyNetworkId,
            RequestedByUserId = actorUserId,
            Status = CompanySettingsChangeStatus.Pending,
            IsInitialSetup = isInitialSetup,
            PayloadJson = json,
            Summary = BuildSummary(payload),
            CreatedAtUtc = DateTime.UtcNow
        };
        _context.CompanySettingsChangeRequests.Add(request);
        await _context.SaveChangesAsync(ct);

        foreach (string partnerUserId in approverUserIds)
        {
            bool autoApprove = string.Equals(partnerUserId, actorUserId, StringComparison.Ordinal);
            _context.CompanySettingsChangeApprovals.Add(new CompanySettingsChangeApproval
            {
                ChangeRequestId = request.Id,
                CompanyNetworkId = companyNetworkId,
                PartnerUserId = partnerUserId,
                Decision = autoApprove
                    ? CompanySettingsApprovalDecision.Approved
                    : CompanySettingsApprovalDecision.Pending,
                DecidedAtUtc = autoApprove ? DateTime.UtcNow : null,
                Note = autoApprove ? "موافقة تلقائية لمقدّم الطلب" : null
            });
        }

        await _context.SaveChangesAsync(ct);

        // If somehow only one left pending and requester was all — check unanimity now.
        await TryFinalizeRequestAsync(request.Id, ct);

        CompanySettingsChangeRequest refreshed = await _context.CompanySettingsChangeRequests
            .AsNoTracking()
            .FirstAsync(r => r.Id == request.Id, ct);

        if (refreshed.Status == CompanySettingsChangeStatus.Approved)
        {
            return CompanySettingsSubmitResult.OkImmediate(
                "تم اعتماد إعدادات الشركة بعد اكتمال الموافقات.",
                setupCompleted: true);
        }

        return CompanySettingsSubmitResult.OkPending(
            "تم إرسال التعديلات لجميع الشركاء. تُعتمد بعد موافقة الجميع.",
            request.Id);
    }

    public async Task<(bool Success, string Message)> DecideAsync(
        int changeRequestId,
        string partnerUserId,
        bool approve,
        string? note,
        CancellationToken ct = default)
    {
        CompanySettingsChangeRequest? request = await _context.CompanySettingsChangeRequests
            .Include(r => r.Approvals)
            .FirstOrDefaultAsync(r => r.Id == changeRequestId, ct);
        if (request == null)
        {
            return (false, "طلب التعديل غير موجود.");
        }

        if (request.Status != CompanySettingsChangeStatus.Pending)
        {
            return (false, "هذا الطلب لم يعد معلّقاً.");
        }

        CompanySettingsChangeApproval? approval = request.Approvals
            .FirstOrDefault(a => a.PartnerUserId == partnerUserId);
        if (approval == null)
        {
            return (false, "لست مدرجاً ضمن الشركاء المطلوب موافقتهم على هذا الطلب.");
        }

        if (approval.Decision != CompanySettingsApprovalDecision.Pending)
        {
            return (false, "سبق أن سجّلت قرارك على هذا الطلب.");
        }

        approval.Decision = approve
            ? CompanySettingsApprovalDecision.Approved
            : CompanySettingsApprovalDecision.Rejected;
        approval.DecidedAtUtc = DateTime.UtcNow;
        approval.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        await _context.SaveChangesAsync(ct);

        if (!approve)
        {
            request.Status = CompanySettingsChangeStatus.Rejected;
            request.ResolvedAtUtc = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);
            return (true, "تم رفض الطلب. لن تُعتمد التعديلات.");
        }

        bool finalized = await TryFinalizeRequestAsync(changeRequestId, ct);
        return finalized
            ? (true, "تمت موافقتك واعتمدت التعديلات بعد اكتمال موافقة الجميع.")
            : (true, "تم تسجيل موافقتك. بانتظار بقية الشركاء.");
    }

    public async Task<List<CompanySettingsChangeRequest>> ListRequestsAsync(
        int companyNetworkId,
        CancellationToken ct = default)
    {
        return await _context.CompanySettingsChangeRequests
            .AsNoTracking()
            .Include(r => r.Approvals)
            .Where(r => r.CompanyNetworkId == companyNetworkId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Take(50)
            .ToListAsync(ct);
    }

    public CompanySettingsPayload? DeserializePayload(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<CompanySettingsPayload>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private async Task<bool> TryFinalizeRequestAsync(int changeRequestId, CancellationToken ct)
    {
        CompanySettingsChangeRequest? request = await _context.CompanySettingsChangeRequests
            .Include(r => r.Approvals)
            .FirstOrDefaultAsync(r => r.Id == changeRequestId, ct);
        if (request == null || request.Status != CompanySettingsChangeStatus.Pending)
        {
            return false;
        }

        if (request.Approvals.Any(a => a.Decision == CompanySettingsApprovalDecision.Rejected))
        {
            request.Status = CompanySettingsChangeStatus.Rejected;
            request.ResolvedAtUtc = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);
            return false;
        }

        if (request.Approvals.Any(a => a.Decision == CompanySettingsApprovalDecision.Pending))
        {
            return false;
        }

        CompanySettingsPayload? payload = DeserializePayload(request.PayloadJson);
        if (payload == null)
        {
            request.Status = CompanySettingsChangeStatus.Rejected;
            request.ResolvedAtUtc = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);
            return false;
        }

        await ApplyPayloadAsync(
            request.CompanyNetworkId,
            request.RequestedByUserId,
            payload,
            markSetupCompleted: true,
            ct);

        request.Status = CompanySettingsChangeStatus.Approved;
        request.ResolvedAtUtc = DateTime.UtcNow;

        List<CompanySettingsChangeRequest> otherPending = await _context.CompanySettingsChangeRequests
            .Where(r =>
                r.CompanyNetworkId == request.CompanyNetworkId
                && r.Id != request.Id
                && r.Status == CompanySettingsChangeStatus.Pending)
            .ToListAsync(ct);
        foreach (CompanySettingsChangeRequest other in otherPending)
        {
            other.Status = CompanySettingsChangeStatus.Cancelled;
            other.ResolvedAtUtc = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync(ct);
        await _accounting.EnsureDefaultChartOfAccountsAsync(request.CompanyNetworkId, ct);
        return true;
    }

    private static bool RequiresConsensus(
        Models.Business.CompanySettings current,
        CompanySettingsPayload payload,
        bool isInitialSetup)
    {
        if (payload.OwnershipType == CompanyOwnershipType.MultiPartner)
        {
            return true;
        }

        if (!isInitialSetup && current.OwnershipType == CompanyOwnershipType.MultiPartner)
        {
            // Switching from multi to sole still needs current partners' approval.
            return true;
        }

        return false;
    }

    private async Task ApplyPayloadAsync(
        int companyNetworkId,
        string actorUserId,
        CompanySettingsPayload payload,
        bool markSetupCompleted,
        CancellationToken ct)
    {
        Models.Business.CompanySettings settings = await EnsureSettingsRowAsync(companyNetworkId, ct);
        settings.OwnershipType = payload.OwnershipType;
        settings.DistributionFeePercent = Math.Round(payload.DistributionFeePercent, 4, MidpointRounding.AwayFromZero);
        settings.UpdatedAtUtc = DateTime.UtcNow;
        settings.UpdatedByUserId = actorUserId;
        if (markSetupCompleted)
        {
            settings.SetupCompleted = true;
            settings.SetupCompletedAtUtc ??= DateTime.UtcNow;
        }

        CompanyZakatPolicy zakat = await EnsureZakatRowAsync(companyNetworkId, ct);
        zakat.EnabledSyp = payload.ZakatEnabledSyp;
        zakat.EnabledUsd = payload.ZakatEnabledUsd;
        zakat.Enabled = payload.ZakatEnabled;
        zakat.Basis = payload.ZakatBasis;
        zakat.AmountOrRateSyp = Math.Round(payload.ZakatAmountOrRateSyp, 4, MidpointRounding.AwayFromZero);
        zakat.AmountOrRateUsd = Math.Round(payload.ZakatAmountOrRateUsd, 4, MidpointRounding.AwayFromZero);
        // توافق مع الأعمدة القديمة
        zakat.AmountOrRate = zakat.EnabledSyp ? zakat.AmountOrRateSyp
            : zakat.EnabledUsd ? zakat.AmountOrRateUsd : 0;
        zakat.Currency = zakat.EnabledUsd && !zakat.EnabledSyp
            ? PricingCurrency.USD
            : PricingCurrency.SYP_New;
        zakat.Frequency = payload.ZakatFrequency;
        zakat.UpdatedAtUtc = DateTime.UtcNow;

        List<CompanyPartner> existing = await _context.CompanyPartners
            .Where(p => p.CompanyNetworkId == companyNetworkId)
            .ToListAsync(ct);

        HashSet<string> keep = payload.Partners.Select(p => p.UserId).ToHashSet(StringComparer.Ordinal);
        foreach (CompanyPartner row in existing)
        {
            CompanyPartnerPayloadItem? match = payload.Partners
                .FirstOrDefault(p => p.UserId == row.UserId);
            if (match == null)
            {
                row.IsActive = false;
                continue;
            }

            row.DisplayName = match.DisplayName.Trim();
            row.SharePercent = Math.Round(match.SharePercent, 4, MidpointRounding.AwayFromZero);
            row.IsFounder = match.IsFounder;
            row.IsActive = true;
            keep.Remove(row.UserId);
        }

        foreach (CompanyPartnerPayloadItem item in payload.Partners.Where(p => keep.Contains(p.UserId)))
        {
            _context.CompanyPartners.Add(new CompanyPartner
            {
                CompanyNetworkId = companyNetworkId,
                UserId = item.UserId,
                DisplayName = item.DisplayName.Trim(),
                SharePercent = Math.Round(item.SharePercent, 4, MidpointRounding.AwayFromZero),
                IsFounder = item.IsFounder,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        await _context.SaveChangesAsync(ct);
    }

    private async Task<string?> ValidatePayloadAsync(
        int companyNetworkId,
        string actorUserId,
        CompanySettingsPayload payload,
        bool isInitialSetup,
        CancellationToken ct)
    {
        if (payload.DistributionFeePercent < 0 || payload.DistributionFeePercent > 100)
        {
            return "نسبة عمولة التوزيع يجب أن تكون بين 0 و 100.";
        }

        if (payload.ZakatEnabledSyp)
        {
            if (payload.ZakatAmountOrRateSyp < 0)
            {
                return "قيمة زكاة الليرة لا يمكن أن تكون سالبة.";
            }

            if (payload.ZakatBasis == CompanyZakatBasis.PercentOfNetProfit
                && payload.ZakatAmountOrRateSyp > 100)
            {
                return "نسبة زكاة الليرة يجب ألا تتجاوز 100%.";
            }
        }

        if (payload.ZakatEnabledUsd)
        {
            if (payload.ZakatAmountOrRateUsd < 0)
            {
                return "قيمة زكاة الدولار لا يمكن أن تكون سالبة.";
            }

            if (payload.ZakatBasis == CompanyZakatBasis.PercentOfNetProfit
                && payload.ZakatAmountOrRateUsd > 100)
            {
                return "نسبة زكاة الدولار يجب ألا تتجاوز 100%.";
            }
        }

        if (payload.Partners == null || payload.Partners.Count == 0)
        {
            return "يجب تحديد شريك واحد على الأقل.";
        }

        if (payload.Partners.Select(p => p.UserId).Distinct(StringComparer.Ordinal).Count() != payload.Partners.Count)
        {
            return "لا يمكن تكرار نفس المستخدم ضمن قائمة الشركاء.";
        }

        decimal shareSum = payload.Partners.Sum(p => p.SharePercent);
        if (Math.Abs(shareSum - 100m) > 0.01m)
        {
            return $"مجموع حصص الشركاء يجب أن يساوي 100% (حالياً {shareSum:0.##}%).";
        }

        if (payload.OwnershipType == CompanyOwnershipType.Sole)
        {
            if (payload.Partners.Count != 1)
            {
                return "الملكية الفردية تتطلب شريكاً واحداً فقط بحصة 100%.";
            }

            if (!string.Equals(payload.Partners[0].UserId, actorUserId, StringComparison.Ordinal))
            {
                return "في الملكية الفردية يجب أن يكون الشريك الوحيد هو مدير الشركة الحالي.";
            }
        }
        else if (payload.Partners.Count < 2)
        {
            return "الملكية المتعددة تتطلب شريكين على الأقل.";
        }

        foreach (CompanyPartnerPayloadItem partner in payload.Partners)
        {
            if (string.IsNullOrWhiteSpace(partner.UserId))
            {
                return "كل شريك يجب أن يرتبط بحساب مستخدم.";
            }

            if (partner.SharePercent <= 0)
            {
                return $"حصة الشريك {partner.DisplayName} يجب أن تكون أكبر من صفر.";
            }

            ApplicationUser? user = await _userManager.FindByIdAsync(partner.UserId);
            if (user == null || !user.IsActive)
            {
                return $"المستخدم المرتبط بالشريك {partner.DisplayName} غير موجود أو غير نشط.";
            }

            if (user.NetworkId != companyNetworkId)
            {
                return $"الشريك {partner.DisplayName} يجب أن يكون حسابه مربوطاً بنفس شبكة الشركة.";
            }

            if (!await _userManager.IsInRoleAsync(user, RoleNames.NetworkAdministrator))
            {
                return $"الشريك {partner.DisplayName} يجب أن يحمل صلاحية مدير شركة (NetworkAdministrator).";
            }

            if (string.IsNullOrWhiteSpace(partner.DisplayName))
            {
                partner.DisplayName = user.FullName ?? user.UserName ?? partner.UserId;
            }
        }

        if (isInitialSetup && payload.OwnershipType == CompanyOwnershipType.MultiPartner
            && !payload.Partners.Any(p => p.UserId == actorUserId))
        {
            return "يجب أن تكون ضمن قائمة الشركاء عند التهيئة المتعددة.";
        }

        return null;
    }

    private async Task<Models.Business.CompanySettings> EnsureSettingsRowAsync(
        int companyNetworkId,
        CancellationToken ct)
    {
        Models.Business.CompanySettings? settings = await _context.CompanySettings
            .FirstOrDefaultAsync(s => s.CompanyNetworkId == companyNetworkId, ct);
        if (settings != null)
        {
            return settings;
        }

        settings = new Models.Business.CompanySettings
        {
            CompanyNetworkId = companyNetworkId,
            OwnershipType = CompanyOwnershipType.Sole,
            SetupCompleted = false,
            DistributionFeePercent = 0,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        _context.CompanySettings.Add(settings);
        await _context.SaveChangesAsync(ct);
        return settings;
    }

    private async Task<CompanyZakatPolicy> EnsureZakatRowAsync(int companyNetworkId, CancellationToken ct)
    {
        CompanyZakatPolicy? zakat = await _context.CompanyZakatPolicies
            .FirstOrDefaultAsync(z => z.CompanyNetworkId == companyNetworkId, ct);
        if (zakat != null)
        {
            return zakat;
        }

        zakat = new CompanyZakatPolicy
        {
            CompanyNetworkId = companyNetworkId,
            Enabled = false,
            EnabledSyp = false,
            EnabledUsd = false,
            Basis = CompanyZakatBasis.PercentOfNetProfit,
            AmountOrRate = 0,
            AmountOrRateSyp = 0,
            AmountOrRateUsd = 0,
            Frequency = CompanyZakatFrequency.Yearly,
            Currency = PricingCurrency.SYP_New,
            UpdatedAtUtc = DateTime.UtcNow
        };
        _context.CompanyZakatPolicies.Add(zakat);
        await _context.SaveChangesAsync(ct);
        return zakat;
    }

    /// <summary>ترحيل صف زكاة قديم (عملة واحدة) إلى ل.س/$ عند أول قراءة.</summary>
    public static void NormalizeLegacyZakat(CompanyZakatPolicy zakat)
    {
        if (zakat.EnabledSyp || zakat.EnabledUsd)
        {
            zakat.Enabled = true;
            return;
        }

        if (!zakat.Enabled)
        {
            return;
        }

        if (zakat.Currency == PricingCurrency.USD)
        {
            zakat.EnabledUsd = true;
            zakat.AmountOrRateUsd = zakat.AmountOrRateUsd > 0 ? zakat.AmountOrRateUsd : zakat.AmountOrRate;
        }
        else
        {
            zakat.EnabledSyp = true;
            zakat.AmountOrRateSyp = zakat.AmountOrRateSyp > 0 ? zakat.AmountOrRateSyp : zakat.AmountOrRate;
        }
    }

    private static string BuildSummary(CompanySettingsPayload payload)
    {
        string ownership = payload.OwnershipType == CompanyOwnershipType.Sole ? "فردي" : "متعدد";
        string zakat = !payload.ZakatEnabled
            ? "بدون زكاة"
            : payload.ZakatEnabledSyp && payload.ZakatEnabledUsd
                ? "زكاة ل.س+$"
                : payload.ZakatEnabledUsd
                    ? "زكاة $"
                    : "زكاة ل.س";
        return $"{ownership} · {payload.Partners.Count} شريك · عمولة {payload.DistributionFeePercent:0.##}% · {zakat}";
    }
}
