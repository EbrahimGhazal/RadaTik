using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceMikroTikScriptService(ApplicationDbContext db) : ICustomerServiceMikroTikScriptService
{
    public MikroTikScriptFieldGateResult ValidateIntakeFields(
        string? boardModel,
        byte? routerOsMajor,
        string? requestDetail)
    {
        if (string.IsNullOrWhiteSpace(boardModel) || boardModel.Trim().Length < 3)
        {
            return new MikroTikScriptFieldGateResult
            {
                IsComplete = false,
                MissingHintArabic = "حدّد موديل اللوحة بدقة (مثال: RB4011iGS+RM أو CCR2004-16G-2S+)."
            };
        }

        if (routerOsMajor is not (6 or 7))
        {
            return new MikroTikScriptFieldGateResult
            {
                IsComplete = false,
                MissingHintArabic = "حدّد إصدار RouterOS الرئيسي: 6 أو 7 فقط."
            };
        }

        if (string.IsNullOrWhiteSpace(requestDetail)
            || requestDetail.Trim().Length < ICustomerServiceMikroTikScriptService.MinRequestDetailLength)
        {
            return new MikroTikScriptFieldGateResult
            {
                IsComplete = false,
                MissingHintArabic =
                    $"اكتب تفاصيل الطلب (≥ {ICustomerServiceMikroTikScriptService.MinRequestDetailLength} حرفاً و≤ {ICustomerServiceMikroTikScriptService.MaxRequestDetailWords} كلمة): الهدف، الواجهات، العناوين/VLAN، وما يجب عدم لمسه."
            };
        }

        int words = CountWords(requestDetail);
        if (words > ICustomerServiceMikroTikScriptService.MaxRequestDetailWords)
        {
            return new MikroTikScriptFieldGateResult
            {
                IsComplete = false,
                MissingHintArabic =
                    $"تفاصيل الطلب تجاوزت الحد: {words} كلمة (الحد الأقصى {ICustomerServiceMikroTikScriptService.MaxRequestDetailWords} كلمة)."
            };
        }

        return new MikroTikScriptFieldGateResult { IsComplete = true };
    }

    public static int CountWords(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        return text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;
    }

    public async Task<CustomerServiceMikroTikScriptDraft> CreateRequestAsync(
        CreateMikroTikScriptRequestCommand command,
        CancellationToken ct = default)
    {
        MikroTikScriptFieldGateResult gate = ValidateIntakeFields(
            command.BoardModel, command.RouterOsMajor, command.RequestDetail);
        if (!gate.IsComplete)
        {
            throw new InvalidOperationException(gate.MissingHintArabic ?? "حقول الطلب غير مكتملة.");
        }

        int companyId = await ResolveCompanyNetworkIdAsync(command.NetworkId, ct);
        DateTime now = DateTime.UtcNow;
        string title = string.IsNullOrWhiteSpace(command.RequestTitle)
            ? Truncate($"طلب سكربت — {command.BoardModel.Trim()}", 200)
            : Truncate(command.RequestTitle.Trim(), 200);

        var row = new CustomerServiceMikroTikScriptDraft
        {
            NetworkId = companyId,
            ConversationId = command.ConversationId,
            CreatedByAiAgentId = command.AiAgentId,
            BoardModel = Truncate(command.BoardModel.Trim(), 120),
            RouterOsMajor = command.RouterOsMajor,
            RequestTitle = title,
            RequestDetail = command.RequestDetail.Trim(),
            Assumptions = TruncateNullable(command.Assumptions, 8000),
            ScriptBody = "# بانتظار مسودة ريان AI — لا تلصق قبل الاعتماد والمراجعة.",
            Warnings = null,
            RiskFlagsJson = "[]",
            Status = MikroTikScriptDraftStatus.Draft,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.CustomerServiceMikroTikScriptDrafts.Add(row);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<CustomerServiceMikroTikScriptDraft> SaveLeadDraftAsync(
        SaveMikroTikLeadDraftCommand command,
        CancellationToken ct = default)
    {
        MikroTikScriptFieldGateResult gate = ValidateIntakeFields(
            command.BoardModel, command.RouterOsMajor, command.RequestDetail);
        if (!gate.IsComplete)
        {
            throw new InvalidOperationException(gate.MissingHintArabic ?? "حقول الطلب غير مكتملة.");
        }

        if (string.IsNullOrWhiteSpace(command.ScriptBody) || command.ScriptBody.Trim().Length < 20)
        {
            throw new InvalidOperationException("نص السكربت قصير جداً أو فارغ.");
        }

        int companyId = await ResolveCompanyNetworkIdAsync(command.NetworkId, ct);
        CustomerServiceMikroTikScriptDraft? row = null;
        if (command.DraftId is > 0)
        {
            row = await db.CustomerServiceMikroTikScriptDrafts
                .FirstOrDefaultAsync(d => d.Id == command.DraftId && d.NetworkId == companyId, ct);
        }

        if (row == null && command.ConversationId is > 0)
        {
            row = await FindOpenDraftForConversationAsync(companyId, command.ConversationId.Value, ct);
            if (row != null)
            {
                row = await db.CustomerServiceMikroTikScriptDrafts
                    .FirstAsync(d => d.Id == row.Id, ct);
            }
        }

        MikroTikScriptScanResult scan = MikroTikScriptSafetyScanner.Scan(command.ScriptBody);
        string warnings = scan.WarningsText;
        if (!string.IsNullOrWhiteSpace(command.ExtraWarnings))
        {
            warnings = (warnings + "\n" + command.ExtraWarnings.Trim()).Trim();
        }

        DateTime now = DateTime.UtcNow;
        string title = string.IsNullOrWhiteSpace(command.RequestTitle)
            ? Truncate($"سكربت {command.BoardModel.Trim()} ROS{command.RouterOsMajor}", 200)
            : Truncate(command.RequestTitle.Trim(), 200);

        if (row == null)
        {
            row = new CustomerServiceMikroTikScriptDraft
            {
                NetworkId = companyId,
                ConversationId = command.ConversationId,
                CreatedByAiAgentId = command.AiAgentId,
                CreatedAtUtc = now
            };
            db.CustomerServiceMikroTikScriptDrafts.Add(row);
        }

        row.CreatedByAiAgentId ??= command.AiAgentId;
        row.ConversationId ??= command.ConversationId;
        row.BoardModel = Truncate(command.BoardModel.Trim(), 120);
        row.RouterOsMajor = command.RouterOsMajor;
        row.RequestTitle = title;
        row.RequestDetail = command.RequestDetail.Trim();
        row.Assumptions = TruncateNullable(command.Assumptions, 8000);
        row.ScriptBody = command.ScriptBody.Trim();
        row.Warnings = TruncateNullable(warnings, 16000);
        row.RiskFlagsJson = scan.RiskFlagsJson;
        row.Status = MikroTikScriptDraftStatus.UnderReview;
        row.ManagerAcknowledgedAtUtc = null;
        row.AcknowledgedByUserId = null;
        row.CopiedAtUtc = null;
        row.ReviewedAtUtc = null;
        row.ReviewedByAiAgentId = null;
        row.ReviewNotes = null;
        row.UpdatedAtUtc = now;

        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<CustomerServiceMikroTikScriptDraft> ApplyReviewAsync(
        ReviewMikroTikScriptCommand command,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(command.NetworkId, ct);
        CustomerServiceMikroTikScriptDraft row = await db.CustomerServiceMikroTikScriptDrafts
            .FirstOrDefaultAsync(d => d.Id == command.DraftId && d.NetworkId == companyId, ct)
            ?? throw new InvalidOperationException("المسودة غير موجودة.");

        string verdict = (command.Verdict ?? string.Empty).Trim().ToLowerInvariant();
        bool approved = verdict is "approved" or "approve" or "ok" or "accept" or "اعتماد" or "موافق";
        DateTime now = DateTime.UtcNow;

        row.ReviewedByAiAgentId = command.AiAgentId;
        row.ReviewNotes = TruncateNullable(command.ReviewNotes, 8000);
        row.ReviewedAtUtc = now;
        row.UpdatedAtUtc = now;

        if (approved)
        {
            // Ready فقط بعد إقرار المدير — نبقي UnderReview حتى Acknowledge
            row.Status = MikroTikScriptDraftStatus.UnderReview;
            row.ManagerAcknowledgedAtUtc = null;
            row.AcknowledgedByUserId = null;
        }
        else
        {
            row.Status = MikroTikScriptDraftStatus.NeedsChanges;
            row.ManagerAcknowledgedAtUtc = null;
            row.AcknowledgedByUserId = null;
        }

        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<CustomerServiceMikroTikScriptDraft?> AcknowledgeAsync(
        int selectedOrCompanyNetworkId,
        int draftId,
        string userId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        CustomerServiceMikroTikScriptDraft? row = await db.CustomerServiceMikroTikScriptDrafts
            .FirstOrDefaultAsync(d => d.Id == draftId && d.NetworkId == companyId, ct);
        if (row == null)
        {
            return null;
        }

        if (row.Status is MikroTikScriptDraftStatus.Draft or MikroTikScriptDraftStatus.NeedsChanges
            or MikroTikScriptDraftStatus.Discarded)
        {
            throw new InvalidOperationException("لا يمكن الإقرار قبل اعتماد المراجع أو أثناء NeedsChanges.");
        }

        if (row.ReviewedAtUtc == null)
        {
            throw new InvalidOperationException("يلزم اعتماد المراجع (وسام AI) قبل إقرار المدير.");
        }

        // بعد needs_changes لا يكون ReviewedAtUtc كافياً — يجب آخر مراجعة approved
        if (row.Status == MikroTikScriptDraftStatus.NeedsChanges)
        {
            throw new InvalidOperationException("المسودة تحتاج تعديلات — أعد المراجعة بعد الإصلاح.");
        }

        DateTime now = DateTime.UtcNow;
        row.ManagerAcknowledgedAtUtc = now;
        row.AcknowledgedByUserId = Truncate(userId, 450);
        row.Status = MikroTikScriptDraftStatus.Ready;
        row.UpdatedAtUtc = now;
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<CustomerServiceMikroTikScriptDraft?> MarkCopiedAsync(
        int selectedOrCompanyNetworkId,
        int draftId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        CustomerServiceMikroTikScriptDraft? row = await db.CustomerServiceMikroTikScriptDrafts
            .FirstOrDefaultAsync(d => d.Id == draftId && d.NetworkId == companyId, ct);
        if (row == null)
        {
            return null;
        }

        if (row.Status != MikroTikScriptDraftStatus.Ready || row.ManagerAcknowledgedAtUtc == null)
        {
            throw new InvalidOperationException("النسخ متاح فقط بعد الحالة Ready وإقرار المدير.");
        }

        row.CopiedAtUtc = DateTime.UtcNow;
        row.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<IReadOnlyList<CustomerServiceMikroTikScriptDraft>> ListAsync(
        int selectedOrCompanyNetworkId,
        int take = 40,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        return await db.CustomerServiceMikroTikScriptDrafts.AsNoTracking()
            .Where(d => d.NetworkId == companyId)
            .OrderByDescending(d => d.UpdatedAtUtc)
            .Take(Math.Clamp(take, 1, 100))
            .ToListAsync(ct);
    }

    public async Task<CustomerServiceMikroTikScriptDraft?> GetAsync(
        int selectedOrCompanyNetworkId,
        int draftId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        return await db.CustomerServiceMikroTikScriptDrafts.AsNoTracking()
            .Include(d => d.CreatedByAiAgent)
            .Include(d => d.ReviewedByAiAgent)
            .FirstOrDefaultAsync(d => d.Id == draftId && d.NetworkId == companyId, ct);
    }

    public async Task<CustomerServiceMikroTikScriptDraft?> FindOpenDraftForConversationAsync(
        int companyNetworkId,
        int conversationId,
        CancellationToken ct = default)
    {
        return await db.CustomerServiceMikroTikScriptDrafts.AsNoTracking()
            .Where(d => d.NetworkId == companyNetworkId
                        && d.ConversationId == conversationId
                        && d.Status != MikroTikScriptDraftStatus.Discarded
                        && d.Status != MikroTikScriptDraftStatus.Ready)
            .OrderByDescending(d => d.Id)
            .FirstOrDefaultAsync(ct);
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

    private static string? TruncateNullable(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string t = value.Trim();
        return t.Length <= max ? t : t[..max];
    }
}
