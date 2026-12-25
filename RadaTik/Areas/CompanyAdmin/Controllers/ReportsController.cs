using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.Services.Documents;
using global::RadaTik.Services.Reports;
using global::RadaTik.ViewModels.CompanyAdmin;
using System.Globalization;
using System.Text;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
[Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Reports)]
public sealed partial class ReportsController : Controller
{
    /// <summary>يُرجَع مع ملف Excel بعد التصدير لتحديث رصيد الهيدر دون إعادة تحميل الصفحة.</summary>
    private const string CompanyWalletBalanceHeaderName = "X-Company-Wallet-Balance";

    private const string DefaultTemplateSample = """
<div style="text-align:center;direction:rtl">
  <h2>{{ReportTitle}}</h2>
  <p>الشركة: <strong>{{CompanyName}}</strong> — الشبكة المحددة: <strong>{{NetworkName}}</strong></p>
  <p>الفترة: من {{PeriodFrom}} إلى {{PeriodTo}} — عدد السجلات: {{RowCount}}</p>
</div>
{{DATA_TABLE}}
<p style="font-size:12px;color:#666;text-align:center">أُعدّ في {{GeneratedAt}}</p>
""";

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IUsageBasedSubscriptionChargeService _usageCharge;
    private readonly ICompanyDocumentAppearanceService _documentAppearance;

    public ReportsController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        IUsageBasedSubscriptionChargeService usageCharge,
        ICompanyDocumentAppearanceService documentAppearance)
    {
        _db = db;
        _userManager = userManager;
        _usageCharge = usageCharge;
        _documentAppearance = documentAppearance;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "التقارير";

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!selectedNetworkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToRoute("networkManager-network");
        }

        Network? selectedNetwork = await _db.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == selectedNetworkId.Value);
        int effectiveCompanyId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId.Value;

        ViewBag.ExportPriceSyp = await GetReportExportPriceHintSypAsync(HttpContext.RequestAborted);
        ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_db, user, _userManager);
        ViewBag.CurrentNetworkId = selectedNetworkId;
        ViewBag.EffectiveCompanyNetworkId = effectiveCompanyId;

        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Templates()
    {
        ViewData["Title"] = "قوالب التقارير";

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!selectedNetworkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToRoute("networkManager-network");
        }

        Network? selectedNetwork = await _db.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == selectedNetworkId.Value);
        int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId.Value;

        Dictionary<CompanyReportKind, DateTime> existing = await _db.NetworkReportTemplates
            .AsNoTracking()
            .Where(t => t.CompanyNetworkId == companyNetworkId)
            .ToDictionaryAsync(t => t.ReportKind, t => t.UpdatedAt);

        ViewBag.ExistingKinds = existing;
        ViewBag.CompanyNetworkId = companyNetworkId;
        ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_db, user, _userManager);
        ViewBag.CurrentNetworkId = selectedNetworkId;

        return View();
    }

    [HttpGet]
    public async Task<IActionResult> EditTemplate(CompanyReportKind kind)
    {
        if (kind is < CompanyReportKind.Subscribers or > CompanyReportKind.Subcontractors)
        {
            return NotFound();
        }

        ViewData["Title"] = "تعديل قالب التقرير";

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!selectedNetworkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToRoute("networkManager-network");
        }

        Network? selectedNetwork = await _db.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == selectedNetworkId.Value);
        int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId.Value;

        NetworkReportTemplate? row = await _db.NetworkReportTemplates
            .FirstOrDefaultAsync(t => t.CompanyNetworkId == companyNetworkId && t.ReportKind == kind);

        ViewBag.Kind = (int)kind;
        ViewBag.KindTitle = ReportTemplateFormatter.GetReportTitleDisplay(kind);
        ViewBag.BodyContent = row?.BodyContent ?? "";
        ViewBag.DefaultSample = DefaultTemplateSample;
        ViewBag.PrintColumns = ReportPrintColumns.Selectable(kind);
        ViewBag.SelectedPrintColumns = ReportPrintColumns.Deserialize(kind, row?.PrintedColumnKeys);
        ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_db, user, _userManager);
        ViewBag.CurrentNetworkId = selectedNetworkId;

        return View();
    }

    public sealed class SaveTemplateForm
    {
        public CompanyReportKind Kind { get; set; }
        public string? BodyContent { get; set; }
        public List<string>? Columns { get; set; }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTemplate(SaveTemplateForm form)
    {
        if (form.Kind is < CompanyReportKind.Subscribers or > CompanyReportKind.Subcontractors)
        {
            TempData["Error"] = "نوع التقرير غير صالح.";
            return RedirectToAction(nameof(Templates));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!selectedNetworkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToRoute("networkManager-network");
        }

        Network? selectedNetwork = await _db.Networks.FirstOrDefaultAsync(n => n.Id == selectedNetworkId.Value);
        if (selectedNetwork == null)
        {
            return RedirectToAction(nameof(Templates));
        }

        int companyNetworkId = selectedNetwork.ParentNetworkId ?? selectedNetwork.Id;

        string? body = string.IsNullOrWhiteSpace(form.BodyContent) ? null : form.BodyContent.Trim();
        string printedColumns = ReportPrintColumns.Serialize(form.Kind, form.Columns ?? []);
        NetworkReportTemplate? row = await _db.NetworkReportTemplates
            .FirstOrDefaultAsync(t => t.CompanyNetworkId == companyNetworkId && t.ReportKind == form.Kind);

        DateTime now = DateTime.UtcNow;
        if (row == null)
        {
            _db.NetworkReportTemplates.Add(new NetworkReportTemplate
            {
                CompanyNetworkId = companyNetworkId,
                ReportKind = form.Kind,
                BodyContent = body,
                PrintedColumnKeys = printedColumns,
                UpdatedAt = now,
                UpdatedByUserId = user.Id
            });
        }
        else
        {
            row.BodyContent = body;
            row.PrintedColumnKeys = printedColumns;

            row.UpdatedAt = now;
            row.UpdatedByUserId = user.Id;
        }

        await _db.SaveChangesAsync();
        TempData["Success"] = AppMessages.OperationSuccess;
        return RedirectToAction(nameof(EditTemplate), new { kind = form.Kind });
    }

    public sealed class ReportRunForm
    {
        public CompanyReportKind Kind { get; set; }
        public CompanyReportPeriodPreset Period { get; set; }
        public DateTime? CustomFrom { get; set; }
        public DateTime? CustomTo { get; set; }
        public List<string>? Columns { get; set; }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Print(ReportRunForm form)
    {
        BuildReportOutcome result = await BuildReportAsync(form, applyExportCharge: false, chargeDescriptionSuffix: null, ct: HttpContext.RequestAborted);
        if (result.Error != null)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }

        return View("Result", result.ViewModel);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportExcel(ReportRunForm form)
    {
        BuildReportOutcome result = await BuildReportAsync(
            form,
            applyExportCharge: true,
            chargeDescriptionSuffix: " — تصدير Excel",
            ct: HttpContext.RequestAborted);
        if (result.Error != null)
        {
            if (IsReportsAjaxRequest(Request))
            {
                return new JsonResult(new { ok = false, error = result.Error }) { StatusCode = 400 };
            }

            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }

        CompanyReportsResultViewModel vm = result.ViewModel!;
        string safeName = SanitizeFileName($"{vm.Title}_{vm.Range.FromInclusive:yyyyMMdd}_{vm.Range.ToInclusive:yyyyMMdd}.xlsx");
        byte[] bytes = BuildExcelBytes(vm);

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user != null)
        {
            decimal? bal = await GetEffectiveCompanyWalletBalanceAsync(user, HttpContext.RequestAborted);
            if (bal.HasValue)
            {
                Response.Headers.Append(
                    CompanyWalletBalanceHeaderName,
                    bal.Value.ToString(CultureInfo.InvariantCulture));
            }
        }

        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", safeName);
    }

    /// <summary>يُستدعى من صفحة نتيجة التقرير بعد تأكيد المستخدم؛ يخصم ثم يعيد JSON ليتابع العميل بـ window.print().</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChargeForPrint([FromForm] ReportRunForm form)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Json(new { ok = false, error = "يجب تسجيل الدخول.", chargedAmount = 0m });
        }

        int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!selectedNetworkId.HasValue)
        {
            return Json(new { ok = false, error = "يرجى تحديد شبكة أولاً.", chargedAmount = 0m });
        }

        Network? selectedNetwork = await _db.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == selectedNetworkId.Value, HttpContext.RequestAborted);
        if (selectedNetwork == null)
        {
            return Json(new { ok = false, error = "تعذر العثور على الشبكة.", chargedAmount = 0m });
        }

        int companyNetworkId = selectedNetwork.ParentNetworkId ?? selectedNetwork.Id;
        CompanyReportDateRange range = CompanyReportDateRange.Resolve(form.Period, form.CustomFrom, form.CustomTo);
        string reportLabel =
            $"{ReportTemplateFormatter.GetReportTitleDisplay(form.Kind)} — {range.FromInclusive:yyyy/MM/dd} → {range.ToInclusive:yyyy/MM/dd}";

        ReportExportChargeResult charge = await _usageCharge.TryChargeReportExportAsync(
            companyNetworkId,
            user.Id,
            reportLabel + " — طباعة",
            HttpContext.RequestAborted);

        if (!charge.Success)
        {
            return Json(new { ok = false, error = charge.ErrorMessage ?? "تعذر تنفيذ العملية المالية.", chargedAmount = 0m, newBalance = (decimal?)null });
        }

        decimal? newBalance = await GetEffectiveCompanyWalletBalanceAsync(user, HttpContext.RequestAborted);
        return Json(new
        {
            ok = true,
            error = (string?)null,
            chargedAmount = charge.ChargedAmountSyp,
            newBalance
        });
    }

    private sealed record BuildReportOutcome(CompanyReportsResultViewModel? ViewModel, string? Error);

    private static bool IsReportsAjaxRequest(HttpRequest request) =>
        string.Equals(request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

    /// <summary>نفس منطق عرض رصيد الهيدر لمدير الشركة (WalletBalanceViewComponent).</summary>
    private async Task<decimal?> GetEffectiveCompanyWalletBalanceAsync(ApplicationUser user, CancellationToken ct)
    {
        if (!User.IsInRole(RoleNames.NetworkAdministrator))
        {
            return null;
        }

        int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!selectedNetworkId.HasValue)
        {
            return null;
        }

        Network? selectedNetwork = await _db.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == selectedNetworkId.Value, ct);
        if (selectedNetwork == null)
        {
            return null;
        }

        int effectiveCompanyId = selectedNetwork.ParentNetworkId ?? selectedNetwork.Id;
        Network? effective = effectiveCompanyId != selectedNetwork.Id
            ? await _db.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == effectiveCompanyId, ct)
            : selectedNetwork;

        return effective?.Balance ?? 0m;
    }

    private async Task<decimal?> GetReportExportPriceHintSypAsync(CancellationToken ct)
    {
        decimal? raw = await _db.FeaturePricings
            .AsNoTracking()
            .Where(p => p.IsActive && p.FeatureKey == FeatureKeys.ReportsExport)
            .OrderByDescending(p => p.Id)
            .Select(p => (decimal?)p.AmountSYP)
            .FirstOrDefaultAsync(ct);

        return raw.HasValue ? WalletMath.CeilSyp(raw.Value) : null;
    }
}
