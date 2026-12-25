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

public partial class MoneyDiaryController
{



    [HttpPost]

    [ValidateAntiForgeryToken]

    public async Task<IActionResult> AddEntry(

      MoneyDiaryEntryType entryType,

      string categoryKey,

      decimal amount,

      PricingCurrency currency,

      DateTime? entryDate,

      string? description,

      bool syncWithCashBox = false)

    {

        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(

          HttpContext, _context, _userManager, User);

        if (scope == null)

        {

            TempData["Error"] = AppMessages.SelectNetworkFirst;

            return RedirectToAction(nameof(Index));

        }



        if (amount <= 0m)

        {

            TempData["Error"] = "المبلغ يجب أن يكون أكبر من صفر.";

            return RedirectToAction(nameof(Index));

        }



        categoryKey = (categoryKey ?? "").Trim();

        if (!MoneyDiaryCategories.All.Any(c => c.Key == categoryKey && c.EntryType == entryType))

        {

            TempData["Error"] = "اختر تصنيفاً صالحاً.";

            return RedirectToAction(nameof(Index));

        }



        PricingCurrency opCurrency = CashBoxHelper.NormalizeOperatingCurrency(currency);

        ApplicationUser? user = await _userManager.GetUserAsync(User);

        DateTime date = entryDate?.Date ?? DateTime.Today;



        MoneyDiaryEntry entry = new()

        {

            CompanyNetworkId = scope.CompanyNetworkId,

            EntryType = entryType,

            CategoryKey = categoryKey,

            Amount = amount,

            Currency = opCurrency,

            EntryDate = date,

            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),

            CreatedByUserId = user?.Id

        };

        _context.MoneyDiaryEntries.Add(entry);

        await _context.SaveChangesAsync();



        if (syncWithCashBox)

        {

            string? cashError = await TrySyncEntryWithCashBoxAsync(

              scope.CompanyNetworkId,

              entry,

              user?.Id ?? string.Empty);

            if (cashError != null)

            {

                TempData["Success"] = "تم تسجيل القيد في الدفتر.";

                TempData["Error"] = cashError;

                return RedirectToAction(nameof(Index), new { year = date.Year, month = date.Month });

            }



            TempData["Success"] = "تم تسجيل القيد وتحديث الصندوق النقدي.";

            return RedirectToAction(nameof(Index), new { year = date.Year, month = date.Month });

        }



        TempData["Success"] = "تم تسجيل القيد (الدفتر فقط — دون المحفظة).";

        return RedirectToAction(nameof(Index), new { year = date.Year, month = date.Month });

    }



    private async Task<string?> TrySyncEntryWithCashBoxAsync(

      int companyNetworkId,

      MoneyDiaryEntry entry,

      string userId)

    {

        if (string.IsNullOrWhiteSpace(userId))

        {

            return "تعذر ربط الصندوق: المستخدم غير معروف.";

        }



        CashBox? box = await CashBoxHelper.GetOrCreateCashBoxAsync(

          _context, CashBoxOwnerType.Network, companyNetworkId);

        if (box == null)

        {

            return "تعذر الوصول للصندوق النقدي.";

        }



        string diaryRef = $"دفتر #{entry.Id}";

        PricingCurrency currency = entry.Currency;



        if (entry.EntryType == MoneyDiaryEntryType.Income)

        {

            decimal before = CashBoxHelper.GetBalance(box, currency);

            CashBoxHelper.ApplyDelta(box, currency, entry.Amount);

            _context.CashBoxDeposits.Add(new CashBoxDeposit

            {

                CashBoxId = box.Id,

                Amount = entry.Amount,

                Currency = currency,

                DepositedAt = entry.EntryDate,

                DepositedByUserId = userId,

                Notes = $"{diaryRef} — {MoneyDiaryCategories.GetLabel(entry.CategoryKey)}",

                BalanceBefore = before,

                BalanceAfter = CashBoxHelper.GetBalance(box, currency)

            });

            await _context.SaveChangesAsync();

            return null;

        }



        if (!CashBoxHelper.HasSufficientBalance(box, currency, entry.Amount))

        {

            return CashBoxHelper.FormatInsufficientBalanceMessage(box, currency, entry.Amount) +

                   " (القيد مسجّل في الدفتر دون تحريك الصندوق).";

        }



        decimal balanceBefore = CashBoxHelper.GetBalance(box, currency);

        CashBoxHelper.ApplyDelta(box, currency, -entry.Amount);

        _context.CashBoxWithdrawals.Add(new CashBoxWithdrawal

        {

            CashBoxId = box.Id,

            Amount = entry.Amount,

            Currency = currency,

            WithdrawnAt = entry.EntryDate,

            WithdrawnByUserId = userId,

            Notes = $"{diaryRef} — {MoneyDiaryCategories.GetLabel(entry.CategoryKey)}",

            BalanceBefore = balanceBefore,

            BalanceAfter = CashBoxHelper.GetBalance(box, currency)

        });

        await _context.SaveChangesAsync();

        return null;

    }



    [HttpPost]

    [ValidateAntiForgeryToken]

    public async Task<IActionResult> DeleteEntry(int id, int year, int month)

    {

        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(

          HttpContext, _context, _userManager, User);

        if (scope == null)
        {
            return RedirectToAction(nameof(Index));
        }

        MoneyDiaryEntry? entry = await _context.MoneyDiaryEntries

          .FirstOrDefaultAsync(e => e.Id == id && e.CompanyNetworkId == scope.CompanyNetworkId);

        if (entry == null)

        {

            TempData["Error"] = "القيد غير موجود.";

            return RedirectToAction(nameof(Index), new { year, month });

        }



        if (entry.MaterialPurchaseInvoiceId.HasValue || entry.MaterialSalesInvoiceId.HasValue)

        {

            TempData["Error"] = "لا يمكن حذف قيد مرتبط بفاتورة مواد من هنا — عدّل الفاتورة.";

            return RedirectToAction(nameof(Index), new { year, month });

        }



        _context.MoneyDiaryEntries.Remove(entry);

        await _context.SaveChangesAsync();

        TempData["Success"] = "تم حذف القيد.";

        return RedirectToAction(nameof(Index), new { year, month });

    }
}
