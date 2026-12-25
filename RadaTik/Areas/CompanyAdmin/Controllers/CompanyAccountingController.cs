using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Domain.Erp;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Models.Business;
using global::RadaTik.Security;
using global::RadaTik.Services;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
[Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Erp)]
public class CompanyAccountingController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICompanyAccountingService _accountingService;
    private readonly AccountingPeriodCloseService _periodCloses;
    private readonly IFinancialStatementService _statements;

    public CompanyAccountingController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        ICompanyAccountingService accountingService,
        AccountingPeriodCloseService periodCloses,
        IFinancialStatementService statements)
    {
        _context = context;
        _userManager = userManager;
        _accountingService = accountingService;
        _periodCloses = periodCloses;
        _statements = statements;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "المحاسبة";
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        await _accountingService.EnsureDefaultChartOfAccountsAsync(scope.CompanyNetworkId);

        ViewBag.CompanyName = scope.CompanyNetworkName;
        ViewBag.Accounts = await _context.ChartOfAccounts.AsNoTracking()
            .Where(a => a.CompanyNetworkId == scope.CompanyNetworkId && a.IsActive)
            .OrderBy(a => a.Code)
            .ToListAsync();

        List<JournalEntry> entries = await _context.JournalEntries.AsNoTracking()
            .Where(e => e.CompanyNetworkId == scope.CompanyNetworkId)
            .OrderByDescending(e => e.EntryDate)
            .ThenByDescending(e => e.Id)
            .Take(50)
            .ToListAsync();
        ViewBag.Entries = entries;

        List<int> installationPaymentIds = entries
            .Where(e => e.SourceType == JournalSourceType.InstallationRevenue && e.SourceId is > 0)
            .Select(e => e.SourceId!.Value)
            .Distinct()
            .ToList();
        ViewBag.InstallationInvoiceByPayment = installationPaymentIds.Count == 0
            ? new Dictionary<int, int>()
            : await _context.SubscriberInstallationInvoicePayments.AsNoTracking()
                .Where(p => installationPaymentIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.SubscriberInstallationInvoiceId);

        DateTime monthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        List<JournalSourceFlowCount> flow = (await _context.JournalEntries.AsNoTracking()
            .Where(e => e.CompanyNetworkId == scope.CompanyNetworkId
                && e.Status == JournalEntryStatus.Posted
                && e.EntryDate >= monthStart)
            .GroupBy(e => e.SourceType)
            .Select(g => new { Source = g.Key, Count = g.Count() })
            .ToListAsync())
            .Select(row => new JournalSourceFlowCount(JournalSourceCatalog.Describe(row.Source), row.Count))
            .OrderBy(row => row.Source.Side)
            .ThenByDescending(row => row.Count)
            .ToList();
        ViewBag.JournalFlow = flow;

        return View();
    }

    [HttpGet]
    public async Task<IActionResult> CreateEntry()
    {
        ViewData["Title"] = "قيد محاسبي جديد";
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        await _accountingService.EnsureDefaultChartOfAccountsAsync(scope.CompanyNetworkId);
        await PopulateAccountsAsync(scope.CompanyNetworkId);

        return View(new JournalEntry
        {
            CompanyNetworkId = scope.CompanyNetworkId,
            EntryDate = DateTime.UtcNow.Date,
            Currency = PricingCurrency.SYP_New,
            Status = JournalEntryStatus.Draft,
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateEntry(
        JournalEntry model,
        int[] accountIds,
        decimal[] debits,
        decimal[] credits,
        string[]? lineDescriptions)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        model.CompanyNetworkId = scope.CompanyNetworkId;
        model.Description = model.Description?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(model.Description))
        {
            ModelState.AddModelError(nameof(model.Description), "وصف القيد مطلوب.");
        }

        List<JournalEntryLine> lines = BuildLines(accountIds, debits, credits, lineDescriptions);
        if (lines.Count < 2)
        {
            ModelState.AddModelError(string.Empty, "يجب إدخال سطرين على الأقل.");
        }

        decimal totalDebit = lines.Sum(l => l.Debit);
        decimal totalCredit = lines.Sum(l => l.Credit);
        if (lines.Count >= 2 && totalDebit != totalCredit)
        {
            ModelState.AddModelError(string.Empty, "مجموع المدين يجب أن يساوي مجموع الدائن.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateAccountsAsync(scope.CompanyNetworkId);
            return View(model);
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        model.CreatedByUserId = user?.Id;
        model.CreatedAt = DateTime.UtcNow;
        model.Status = JournalEntryStatus.Draft;
        model.Lines = lines;
        _context.JournalEntries.Add(model);
        await _context.SaveChangesAsync();
        TempData["Success"] = "تم حفظ القيد كمسودة.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PostEntry(int id)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction(nameof(Index));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        (bool success, string message) = await _accountingService.PostJournalEntryAsync(
            id, scope.CompanyNetworkId, user?.Id ?? string.Empty);

        TempData[success ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Periods()
    {
        ViewData["Title"] = "إقفال الفترات";
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        ViewBag.CompanyName = scope.CompanyNetworkName;
        ViewBag.ClosedPeriods = await _periodCloses.ListAsync(scope.CompanyNetworkId);
        ViewBag.DefaultYear = DateTime.Today.Year;
        ViewBag.DefaultMonth = DateTime.Today.Month;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ClosePeriod(int year, int month, string? notes)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction(nameof(Periods));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        (bool success, string message) = await _periodCloses.CloseMonthAsync(
            scope.CompanyNetworkId, year, month, user?.Id, notes);
        TempData[success ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(Periods));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReopenPeriod(int id)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction(nameof(Periods));
        }

        (bool success, string message) = await _periodCloses.ReopenMonthAsync(scope.CompanyNetworkId, id);
        TempData[success ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(Periods));
    }

    [HttpGet]
    public async Task<IActionResult> Statements(
        DateTime? fromDate,
        DateTime? toDate,
        DateTime? asOfDate,
        PricingCurrency? currency)
    {
        ViewData["Title"] = "القوائم المالية";
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        PricingCurrency reportCurrency = CashBoxHelper.NormalizeOperatingCurrency(
            currency ?? PricingCurrency.SYP_New);
        DateTime from = (fromDate ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)).Date;
        DateTime to = (toDate ?? DateTime.Today).Date;
        DateTime asOf = (asOfDate ?? DateTime.Today).Date;
        if (to < from)
        {
            to = from;
        }

        await _accountingService.EnsureDefaultChartOfAccountsAsync(scope.CompanyNetworkId);

        ViewBag.CompanyName = scope.CompanyNetworkName;
        ViewBag.FromDate = from.ToString("yyyy-MM-dd");
        ViewBag.ToDate = to.ToString("yyyy-MM-dd");
        ViewBag.AsOfDate = asOf.ToString("yyyy-MM-dd");
        ViewBag.Currency = reportCurrency;
        ViewBag.ProfitAndLoss = await _statements.BuildProfitAndLossAsync(
            scope.CompanyNetworkId, from, to, reportCurrency);
        ViewBag.BalanceSheet = await _statements.BuildBalanceSheetAsync(
            scope.CompanyNetworkId, asOf, reportCurrency);
        return View();
    }

    private static List<JournalEntryLine> BuildLines(
        int[] accountIds,
        decimal[] debits,
        decimal[] credits,
        string[]? lineDescriptions)
    {
        List<JournalEntryLine> lines = new List<JournalEntryLine>();
        int count = Math.Min(accountIds.Length, Math.Min(debits.Length, credits.Length));
        for (int i = 0; i < count; i++)
        {
            if (accountIds[i] <= 0 || (debits[i] == 0 && credits[i] == 0))
            {
                continue;
            }

            lines.Add(new JournalEntryLine
            {
                ChartOfAccountId = accountIds[i],
                Debit = debits[i],
                Credit = credits[i],
                LineDescription = lineDescriptions != null && i < lineDescriptions.Length
                    ? lineDescriptions[i]?.Trim()
                    : null,
            });
        }

        return lines;
    }

    private async Task<CompanyBusinessScopeHelper.CompanyScope?> ResolveScopeAsync()
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
        }

        return scope;
    }

    private async Task PopulateAccountsAsync(int companyNetworkId)
    {
        ViewBag.AccountsSelect = await _context.ChartOfAccounts.AsNoTracking()
            .Where(a => a.CompanyNetworkId == companyNetworkId && a.IsActive)
            .OrderBy(a => a.Code)
            .Select(a => new SelectListItem { Value = a.Id.ToString(), Text = $"{a.Code} — {a.Name}" })
            .ToListAsync();
    }
}
