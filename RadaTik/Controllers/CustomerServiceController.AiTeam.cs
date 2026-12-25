using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.CustomerService;
using RadaTik.ViewModels.CustomerService;

namespace RadaTik.Controllers;

public partial class CustomerServiceController
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveAiAgent(
        int id,
        string displayName,
        AiEmployeeGender gender,
        bool isEnabled,
        string? systemPromptOverride,
        bool allowReply,
        bool allowCreateTicket,
        bool allowHandoff,
        bool allowCreateSocialPost,
        bool allowReferPeer,
        bool allowPublishTechnicalReport,
        bool allowPublishStudyReport,
        int sortOrder,
        CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Settings));
        }

        CustomerServiceAiAllowedActions actions = CustomerServiceAiAllowedActions.None;
        if (allowReply)
        {
            actions |= CustomerServiceAiAllowedActions.Reply;
        }

        if (allowCreateTicket)
        {
            actions |= CustomerServiceAiAllowedActions.CreateTicket;
        }

        if (allowHandoff)
        {
            actions |= CustomerServiceAiAllowedActions.Handoff;
        }

        if (allowCreateSocialPost)
        {
            actions |= CustomerServiceAiAllowedActions.CreateSocialPost;
        }

        if (allowReferPeer)
        {
            actions |= CustomerServiceAiAllowedActions.ReferPeer;
        }

        if (allowPublishTechnicalReport)
        {
            actions |= CustomerServiceAiAllowedActions.PublishTechnicalReport;
        }

        if (allowPublishStudyReport)
        {
            actions |= CustomerServiceAiAllowedActions.PublishStudyReport;
        }

        SaveAiAgentResult saved = await _aiTeam.SaveAgentAsync(networkId.Value, new NetworkCustomerServiceAiAgent
        {
            Id = id,
            DisplayName = displayName,
            Gender = gender,
            IsEnabled = isEnabled,
            SystemPromptOverride = systemPromptOverride,
            AllowedActions = actions,
            SortOrder = sortOrder
        }, ct);

        if (saved == SaveAiAgentResult.NotFound)
        {
            TempData["Error"] = "تعذر حفظ موظف AI — لم يُعثر على الدور ضمن شبكتك. حدّث الصفحة وحاول مجدداً.";
            return RedirectToAction(nameof(Settings));
        }

        if (saved == SaveAiAgentResult.EntitlementRequired)
        {
            TempData["Error"] = "لا يمكن تفعيل هذا الموظف دون اشتراك فعّال لدور AI. اطلب الاشتراك من خدمات الشركة أولاً.";
            return RedirectToAction(nameof(Settings));
        }

        TempData["Success"] = isEnabled
            ? "تم حفظ وتفعيل موظف AI."
            : "تم حفظ موظف AI (غير مفعّل).";
        return RedirectToAction(nameof(Settings));
    }

    [HttpGet]
    public async Task<IActionResult> AiTeamReport(DateTime? from, DateTime? to, CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة مرتبطة بحسابك.";
            return RedirectToAction("Index", "Dashboard");
        }

        DateTime toDate = (to ?? DateTime.Today).Date;
        DateTime fromDate = (from ?? toDate.AddDays(-6)).Date;
        if (fromDate > toDate)
        {
            (fromDate, toDate) = (toDate, fromDate);
        }

        CustomerServiceAiTeamReport report = await _aiReport.BuildAsync(networkId.Value, fromDate, toDate, ct);
        ViewData["Title"] = "تقرير فريق موظفي AI";
        ViewBag.From = fromDate.ToString("yyyy-MM-dd");
        ViewBag.To = toDate.ToString("yyyy-MM-dd");
        return View("~/Views/CustomerService/AiTeamReport.cshtml", report);
    }

    [HttpGet]
    public async Task<IActionResult> AiAgents(CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة مرتبطة بحسابك.";
            return RedirectToAction("Index", "Dashboard");
        }

        CustomerServiceAiTeamSnapshot team = await _aiTeam.GetTeamSnapshotAsync(networkId.Value, ct);
        List<NetworkCustomerServiceAiAgent> agents = team.Agents
            .Where(a => a.Role != CustomerServiceAiAgentRole.InternalCopilot)
            .OrderBy(a => a.SortOrder)
            .ThenBy(a => a.Id)
            .ToList();

        NetworkCustomerServiceSettings settings = await _ops.GetOrCreateSettingsAsync(networkId.Value, ct);
        AiDutySlot currentSlot = CustomerServiceAiDutyRoster.GetCurrentSlot(
            CustomerServiceAiDutyRoster.BuildFromSettings(settings));

        ViewData["Title"] = "موظفو AI";
        ViewData["BodyClass"] = "cs-settings-page";
        ViewBag.CurrentDutySlot = currentSlot;
        return View("~/Views/CustomerService/AiAgents.cshtml", agents);
    }

    [HttpGet]
    public async Task<IActionResult> AiTraining(CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة مرتبطة بحسابك.";
            return RedirectToAction("Index", "Dashboard");
        }

        // يضمن بذرة المعرفة التدريبية الجديدة
        await _aiTeam.EnsureSeededAsync(networkId.Value, ct);
        CustomerServiceAiTeamSnapshot team = await _aiTeam.GetTeamSnapshotAsync(networkId.Value, ct);

        ViewData["Title"] = "تدريب فريق AI";
        ViewData["BodyClass"] = "cs-settings-page";
        ViewBag.Agents = team.Agents;
        ViewBag.Knowledge = team.Knowledge;
        ViewBag.Scenarios = CustomerServiceAiTrainingCatalog.Scenarios;
        ViewBag.KnowledgeSeeds = CustomerServiceAiTrainingCatalog.KnowledgeSeeds;
        ViewBag.TodayCurriculum = CustomerServiceAiTrainingCatalog.TodayCurriculum;
        return View("~/Views/CustomerService/AiTraining.cshtml");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AiTrainingRunToday(bool force, CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة مرتبطة بحسابك.";
            return RedirectToAction(nameof(AiTraining));
        }

        AiCurriculumTrainingResult result = await _curriculumTraining.RunTodayAsync(
            networkId.Value, user.Id, force, ct);
        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(AiTraining));
    }

    [HttpGet]
    public async Task<IActionResult> AiWorkforce(CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة مرتبطة بحسابك.";
            return RedirectToAction("Index", "Dashboard");
        }

        try
        {
            await _workforce.DetectAndNotifySlackAsync(networkId.Value, ct);
        }
        catch
        {
            // لا تمنع عرض الصفحة إن فشل فحص التقاعس
        }

        AiWorkforceDashboard dash = await _workforce.GetDashboardAsync(networkId.Value, ct);
        ViewData["Title"] = "تنظيم عمل AI";
        return View("~/Views/CustomerService/AiWorkforce.cshtml", dash);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAiWorkReport(
        AiWorkReportPeriod period,
        int? agentId,
        CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(AiWorkforce));
        }

        if (period is not (AiWorkReportPeriod.Daily or AiWorkReportPeriod.Weekly or AiWorkReportPeriod.Monthly))
        {
            period = AiWorkReportPeriod.Daily;
        }

        try
        {
            AiWorkReportResult result = await _workforce.CreateWorkReportAsync(
                networkId.Value, period, agentId is > 0 ? agentId : null, user.Id, ct);
            TempData["Success"] = $"تم إنشاء «{result.Saved.Title}».";
            return RedirectToAction(nameof(AiWorkReport), new { id = result.Saved.Id });
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(AiWorkforce));
        }
    }

    [HttpGet]
    public async Task<IActionResult> AiWorkReport(int id, CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(AiWorkforce));
        }

        CustomerServiceAiWorkReport? report = await _workforce.GetWorkReportAsync(networkId.Value, id, ct);
        if (report == null)
        {
            TempData["Error"] = "التقرير غير موجود.";
            return RedirectToAction(nameof(AiWorkforce));
        }

        ViewData["Title"] = report.Title;
        return View("~/Views/CustomerService/AiWorkReport.cshtml", report);
    }

    [HttpGet]
    public async Task<IActionResult> AiAgent(int id, DateTime? from, DateTime? to, CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة مرتبطة بحسابك.";
            return RedirectToAction("Index", "Dashboard");
        }

        DateTime toDate = (to ?? DateTime.Today).Date;
        DateTime fromDate = (from ?? toDate.AddDays(-6)).Date;
        if (fromDate > toDate)
        {
            (fromDate, toDate) = (toDate, fromDate);
        }

        CustomerServiceAiAgentHubReport? report =
            await _aiReport.GetAgentReportAsync(networkId.Value, id, fromDate, toDate, ct);
        if (report == null)
        {
            TempData["Error"] = "لم يُعثر على موظف AI.";
            return RedirectToAction(nameof(AiAgents));
        }

        ViewData["Title"] = $"موظف AI — {report.Agent.EmployeeName}";
        ViewData["BodyClass"] = "cs-settings-page";
        ViewBag.From = fromDate.ToString("yyyy-MM-dd");
        ViewBag.To = toDate.ToString("yyyy-MM-dd");
        return View("~/Views/CustomerService/AiAgent.cshtml", report);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveKnowledge(
        int id,
        string title,
        string body,
        string? tags,
        bool isEnabled,
        int sortOrder,
        CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Settings));
        }

        await _aiTeam.SaveKnowledgeAsync(networkId.Value, new NetworkCustomerServiceKnowledgeEntry
        {
            Id = id,
            Title = title ?? "",
            Body = body ?? "",
            Tags = tags,
            IsEnabled = isEnabled,
            SortOrder = sortOrder
        }, ct);

        TempData["Success"] = "تم حفظ بند المعرفة.";
        return RedirectToAction(nameof(Settings));
    }
}
