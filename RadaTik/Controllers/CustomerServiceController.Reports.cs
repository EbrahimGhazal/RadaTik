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
    [HttpGet]
    public async Task<IActionResult> AiTechnicalReports(CancellationToken ct)
    {
        if (!await CanUseAsync())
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

        IReadOnlyList<CustomerServiceAiTechnicalReport> reports =
            await _technicalReports.ListAsync(networkId.Value, 40, ct);
        ViewData["Title"] = "التقارير التقنية";
        return View("~/Views/CustomerService/AiTechnicalReports.cshtml", reports);
    }

    [HttpGet]
    public async Task<IActionResult> AiTechnicalReport(int id, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(AiTechnicalReports));
        }

        CustomerServiceAiTechnicalReport? report =
            await _technicalReports.GetAsync(networkId.Value, id, ct);
        if (report == null)
        {
            TempData["Error"] = "التقرير غير موجود.";
            return RedirectToAction(nameof(AiTechnicalReports));
        }

        ViewData["Title"] = report.Title;
        return View("~/Views/CustomerService/AiTechnicalReport.cshtml", report);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAiTechnicalReport(
        AiTechnicalReportPeriod period,
        CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(AiTechnicalReports));
        }

        if (period is not (AiTechnicalReportPeriod.Daily or AiTechnicalReportPeriod.Weekly
            or AiTechnicalReportPeriod.Monthly or AiTechnicalReportPeriod.AdHoc))
        {
            period = AiTechnicalReportPeriod.Daily;
        }

        CustomerServiceAiTechnicalReport report = await _technicalReports.CreateFromLiveTrafficAsync(
            new CreateTechnicalReportCommand
            {
                NetworkId = networkId.Value,
                Period = period
            }, ct);

        TempData["Success"] = $"تم إنشاء التقرير #{report.Id} من عيّنات الترافك الحية ({report.SampleCount:N0} عيّنة).";
        return RedirectToAction(nameof(AiTechnicalReport), new { id = report.Id });
    }

    [HttpGet]
    public async Task<IActionResult> AiStudyReports(CancellationToken ct)
    {
        if (!await CanUseAsync())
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

        // أنشئ تقرير الشهر الحالي (من أول الشهر حتى اليوم) إن لم يكن موجوداً.
        await _studyReports.EnsureMonthToDateAsync(networkId.Value, ct);

        IReadOnlyList<CustomerServiceAiStudyReport> reports =
            await _studyReports.ListAsync(networkId.Value, 40, ct);
        ViewData["Title"] = "تقارير الدراسات";
        return View("~/Views/CustomerService/AiStudyReports.cshtml", reports);
    }

    [HttpGet]
    public async Task<IActionResult> AiStudyReport(int id, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(AiStudyReports));
        }

        CustomerServiceAiStudyReport? report =
            await _studyReports.GetAsync(networkId.Value, id, ct);
        if (report == null)
        {
            TempData["Error"] = "التقرير غير موجود.";
            return RedirectToAction(nameof(AiStudyReports));
        }

        ViewData["Title"] = report.Title;
        return View("~/Views/CustomerService/AiStudyReport.cshtml", report);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAiStudyReport(
        AiStudyReportPeriod period,
        CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(AiStudyReports));
        }

        if (period is not (AiStudyReportPeriod.Daily or AiStudyReportPeriod.Weekly
            or AiStudyReportPeriod.Monthly or AiStudyReportPeriod.AdHoc))
        {
            period = AiStudyReportPeriod.Daily;
        }

        CustomerServiceAiStudyReport report = await _studyReports.CreateFromOperationalDataAsync(
            new CreateStudyReportCommand
            {
                NetworkId = networkId.Value,
                Period = period
            }, ct);

        TempData["Success"] = $"تم إنشاء تقرير الدراسات #{report.Id} ({report.SampleCount:N0} عيّنة تشغيلية).";
        return RedirectToAction(nameof(AiStudyReport), new { id = report.Id });
    }

    [HttpGet]
    public async Task<IActionResult> AiMikroTikScripts(CancellationToken ct)
    {
        if (!await CanUseAsync())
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

        IReadOnlyList<CustomerServiceMikroTikScriptDraft> drafts =
            await _mikroTikScripts.ListAsync(networkId.Value, 40, ct);
        ViewData["Title"] = "سكربتات MikroTik";
        return View("~/Views/CustomerService/AiMikroTikScripts.cshtml", drafts);
    }

    [HttpGet]
    public async Task<IActionResult> AiMikroTikScript(int id, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(AiMikroTikScripts));
        }

        CustomerServiceMikroTikScriptDraft? draft =
            await _mikroTikScripts.GetAsync(networkId.Value, id, ct);
        if (draft == null)
        {
            TempData["Error"] = "المسودة غير موجودة.";
            return RedirectToAction(nameof(AiMikroTikScripts));
        }

        ViewData["Title"] = draft.RequestTitle;
        ViewData["HasCriticalRisk"] = MikroTikScriptSafetyScanner.TryParseHasCritical(draft.RiskFlagsJson);
        ViewData["CanCopy"] = draft.Status == MikroTikScriptDraftStatus.Ready
                              && draft.ManagerAcknowledgedAtUtc.HasValue;
        ViewData["CanAcknowledge"] = draft.Status == MikroTikScriptDraftStatus.UnderReview
                                     && draft.ReviewedAtUtc.HasValue;
        bool awaitingScript = draft.Status is MikroTikScriptDraftStatus.Draft or MikroTikScriptDraftStatus.NeedsChanges
            || string.IsNullOrWhiteSpace(draft.ScriptBody)
            || draft.ScriptBody.Contains("بانتظار مسودة ريان", StringComparison.Ordinal);
        ViewData["CanGenerateScript"] = awaitingScript
            && draft.Status is not MikroTikScriptDraftStatus.Ready
            && draft.Status is not MikroTikScriptDraftStatus.Discarded;
        ViewData["AwaitingScript"] = awaitingScript;
        return View("~/Views/CustomerService/AiMikroTikScript.cshtml", draft);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult CreateAiMikroTikScriptRequest(
        string boardModel,
        byte routerOsMajor,
        string requestTitle,
        string requestDetail,
        string? assumptions,
        CancellationToken ct)
    {
        TempData["Info"] = "توليد سكربتات MikroTik انتقل إلى مكتبة برمجة MikroTik. هذا المسار أرشيف للقراءة فقط.";
        return RedirectToProgrammingLibrary();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult GenerateAiMikroTikScript(int id, CancellationToken ct)
    {
        TempData["Info"] = "توليد سكربتات MikroTik انتقل إلى مكتبة برمجة MikroTik.";
        return RedirectToProgrammingLibrary();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AcknowledgeAiMikroTikScript(int id, bool confirmHighRisk, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(AiMikroTikScripts));
        }

        if (!confirmHighRisk)
        {
            TempData["Error"] = "يجب تأكيد الإقرار قبل تفعيل النسخ.";
            return RedirectToAction(nameof(AiMikroTikScript), new { id });
        }

        try
        {
            CustomerServiceMikroTikScriptDraft? draft =
                await _mikroTikScripts.AcknowledgeAsync(networkId.Value, id, user.Id, ct);
            if (draft == null)
            {
                TempData["Error"] = "المسودة غير موجودة.";
                return RedirectToAction(nameof(AiMikroTikScripts));
            }

            TempData["Success"] = $"تم إقرار المسودة #{draft.Id} — أصبحت جاهزة للنسخ اليدوي.";
            return RedirectToAction(nameof(AiMikroTikScript), new { id });
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(AiMikroTikScript), new { id });
        }
    }

    private IActionResult RedirectToProgrammingLibrary()
    {
        string? area = RouteData.Values["area"]?.ToString();
        if (string.Equals(area, "CompanyEmployee", StringComparison.OrdinalIgnoreCase)
            || User.IsInRole(RoleNames.CompanyEmployee)
            || User.IsInRole(RoleNames.EmployeeLegacy))
        {
            return Redirect("/employee/MikroTikProgramming");
        }

        return Redirect("/networkManager/MikroTikProgramming");
    }
}
