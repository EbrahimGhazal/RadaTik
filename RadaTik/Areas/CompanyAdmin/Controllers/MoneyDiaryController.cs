using ClosedXML.Excel;

using Microsoft.AspNetCore.Authorization;

using Microsoft.AspNetCore.Identity;

using Microsoft.AspNetCore.Mvc;

using Microsoft.EntityFrameworkCore;

using RadaTik.Areas.CompanyAdmin.ViewModels;

using global::RadaTik.Constants;

using global::RadaTik.Data;

using global::RadaTik.Helpers;

using global::RadaTik.Models;

using global::RadaTik.Models.Business;

using global::RadaTik.Security;

namespace RadaTik.Areas.CompanyAdmin.Controllers;



[Area("CompanyAdmin")]

[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]

[Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.MoneyDiary)]

public partial class MoneyDiaryController : Controller
{

    private readonly ApplicationDbContext _context;

    private readonly UserManager<ApplicationUser> _userManager;



    public MoneyDiaryController(ApplicationDbContext context, UserManager<ApplicationUser> userManager)

    {

        _context = context;

        _userManager = userManager;

    }



    [HttpGet]

    public async Task<IActionResult> Index(

      int? year,

      int? month,

      decimal? prefillAmount,

      int? prefillEntryType,

      string? prefillCategoryKey,

      string? prefillDescription)

    {

        ViewData["Title"] = "دفتر الإيراد والمصروف";

        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(

          HttpContext, _context, _userManager, User);

        if (scope == null)

        {

            TempData["Error"] = AppMessages.SelectNetworkFirst;

            return RedirectToAction("Index", "Network");

        }



        (int y, int m) = NormalizeYearMonth(year, month);

        MoneyDiaryIndexViewModel vm = await LoadMonthViewModelAsync(scope.CompanyNetworkId, y, m);



        ViewBag.CompanyName = scope.CompanyNetworkName;

        ViewBag.BusinessModuleTitle = "دفتر الإيراد والمصروف";

        ViewBag.BusinessModuleHint =

          "تقرير شهري منفصل عن محفظة RadaTik. القيود اليدوية يمكن ربطها بالصندوق اختيارياً. فواتير «من المحفظة» لا تُسجَّل هنا.";



        if (prefillAmount.HasValue && prefillAmount.Value > 0m)

        {

            ViewBag.PrefillEntryType = prefillEntryType ?? (int)MoneyDiaryEntryType.Expense;

            ViewBag.PrefillCategoryKey = string.IsNullOrWhiteSpace(prefillCategoryKey) ? "expense_salary" : prefillCategoryKey;

            ViewBag.PrefillAmount = prefillAmount.Value;

            ViewBag.PrefillDescription = prefillDescription;

            ViewBag.ShowPayrollDiaryHint = prefillEntryType == (int)MoneyDiaryEntryType.Expense

              && string.Equals(prefillCategoryKey, "expense_salary", StringComparison.Ordinal);

            ViewBag.ShowMaintenanceDiaryHint = string.Equals(prefillCategoryKey, "income_maintenance", StringComparison.Ordinal)

              || string.Equals(prefillCategoryKey, "expense_maintenance", StringComparison.Ordinal);

        }



        return View(vm);

    }



    [HttpGet]

    public async Task<IActionResult> Print(int? year, int? month)

    {

        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(

          HttpContext, _context, _userManager, User);

        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        (int y, int m) = NormalizeYearMonth(year, month);

        MoneyDiaryIndexViewModel vm = await LoadMonthViewModelAsync(scope.CompanyNetworkId, y, m);

        ViewBag.CompanyName = scope.CompanyNetworkName;

        ViewBag.PrintTitle = "دفتر الإيراد والمصروف";

        await PrintStampSignatureHelper.ApplyToViewBagAsync(this, _context, scope.CompanyNetworkId);

        return View("Print", vm);

    }



    [HttpGet]

    public async Task<IActionResult> ExportExcel(int? year, int? month)

    {

        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(

          HttpContext, _context, _userManager, User);

        if (scope == null)
        {
            return RedirectToAction(nameof(Index));
        }

        (int y, int m) = NormalizeYearMonth(year, month);

        MoneyDiaryIndexViewModel vm = await LoadMonthViewModelAsync(scope.CompanyNetworkId, y, m);

        string fileName = CompanyBusinessExcelHelper.SanitizeFileName($"دفتر_{scope.CompanyNetworkName}_{y}_{m:D2}.xlsx");



        byte[] bytes = CompanyBusinessExcelHelper.BuildWorkbook(ws =>

        {

            ws.Cell(1, 1).Value = $"دفتر الإيراد والمصروف — {scope.CompanyNetworkName} — {y}/{m}";

            ws.Cell(2, 1).Value =

          $"ل.س.ج: إيراد {vm.TotalIncomeSyp:N2} | مصروف {vm.TotalExpenseSyp:N2} | صافي {vm.NetSyp:N2}";

            ws.Cell(3, 1).Value =

          $"$: إيراد {vm.TotalIncomeUsd:N2} | مصروف {vm.TotalExpenseUsd:N2} | صافي {vm.NetUsd:N2}";

            int row = 5;

            ws.Cell(row, 1).Value = "التاريخ";

            ws.Cell(row, 2).Value = "النوع";

            ws.Cell(row, 3).Value = "التصنيف";

            ws.Cell(row, 4).Value = "العملة";

            ws.Cell(row, 5).Value = "المبلغ";

            ws.Cell(row, 6).Value = "الوصف";

            ws.Row(row).Style.Font.Bold = true;

            row++;

            foreach (MoneyDiaryEntry e in vm.Entries.OrderBy(x => x.EntryDate))

            {

                ws.Cell(row, 1).Value = e.EntryDate.ToString("yyyy-MM-dd");

                ws.Cell(row, 2).Value = e.EntryType == MoneyDiaryEntryType.Income ? "إيراد" : "مصروف";

                ws.Cell(row, 3).Value = MoneyDiaryCategories.GetLabel(e.CategoryKey);

                ws.Cell(row, 4).Value = CurrencyHelper.GetSymbol(e.Currency);

                ws.Cell(row, 5).Value = e.Amount;

                ws.Cell(row, 6).Value = e.Description ?? "";

                row++;

            }

        });



        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);

    }



    private static (int Year, int Month) NormalizeYearMonth(int? year, int? month)

    {

        int y = year ?? DateTime.Today.Year;

        int m = month ?? DateTime.Today.Month;

        if (m < 1)
        {
            m = 1;
        }

        if (m > 12)
        {
            m = 12;
        }

        return (y, m);

    }



    private static MoneyDiaryIndexViewModel LoadTotals(int year, int month, List<MoneyDiaryEntry> entries) =>

      new()

      {

          Year = year,

          Month = month,

          TotalIncomeSyp = SumByCurrency(entries, MoneyDiaryEntryType.Income, PricingCurrency.SYP_New),

          TotalExpenseSyp = SumByCurrency(entries, MoneyDiaryEntryType.Expense, PricingCurrency.SYP_New),

          TotalIncomeUsd = SumByCurrency(entries, MoneyDiaryEntryType.Income, PricingCurrency.USD),

          TotalExpenseUsd = SumByCurrency(entries, MoneyDiaryEntryType.Expense, PricingCurrency.USD),

          Entries = entries

      };



    private static decimal SumByCurrency(

      IEnumerable<MoneyDiaryEntry> entries,

      MoneyDiaryEntryType type,

      PricingCurrency currency) =>

      entries.Where(e => e.EntryType == type && e.Currency == currency).Sum(e => e.Amount);



    private async Task<MoneyDiaryIndexViewModel> LoadMonthViewModelAsync(

      int companyNetworkId,

      int year,

      int month)

    {

        DateTime from = new DateTime(year, month, 1);

        DateTime to = from.AddMonths(1);

        List<MoneyDiaryEntry> entries = await _context.MoneyDiaryEntries

          .AsNoTracking()

          .Include(e => e.CreatedByUser)

          .Where(e => e.CompanyNetworkId == companyNetworkId && e.EntryDate >= from && e.EntryDate < to)

          .OrderByDescending(e => e.EntryDate)

          .ThenByDescending(e => e.Id)

          .ToListAsync();



        return LoadTotals(year, month, entries);

    }
}
