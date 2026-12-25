using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Profiles;

namespace RadaTik.Controllers;

public partial class ProfileController
{
    /// <summary>تنزيل قالب Excel لاستيراد البروفايلات.</summary>
    [HttpGet]
    public IActionResult DownloadProfileExcelImportTemplate(
        [FromServices] IProfileExcelImportService importService)
    {
        byte[] bytes = importService.BuildTemplateWorkbook();
        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "قالب_استيراد_البروفايلات.xlsx");
    }

    /// <summary>تصدير بروفايلات الشبكة الحالية إلى Excel.</summary>
    [HttpGet]
    public async Task<IActionResult> ExportToExcel(
        int? serverId,
        [FromServices] IProfileExcelImportService importService)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network");
        }

        if (serverId is > 0)
        {
            bool serverOk = await _context.MikroTikServers.AsNoTracking()
                .AnyAsync(s => s.Id == serverId.Value && s.NetworkId == networkId.Value);
            if (!serverOk)
            {
                TempData["ErrorMessage"] = "الخادم المحدد غير متاح في الشبكة الحالية.";
                return RedirectToAction(nameof(Index));
            }
        }

        byte[] bytes = await importService.BuildExportWorkbookAsync(networkId.Value, serverId);
        string suffix = serverId is > 0 ? $"_srv{serverId}" : string.Empty;
        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"البروفايلات_{DateTime.Now:yyyyMMdd}{suffix}.xlsx");
    }

    /// <summary>استيراد بروفايلات جديدة من ملف Excel/CSV.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ImportFromExcel(
        IFormFile? file,
        int? serverId,
        [FromServices] IProfileExcelImportService importService)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (user == null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network");
        }

        int? defaultServerId = serverId is > 0 ? serverId : null;
        if (defaultServerId.HasValue)
        {
            bool serverOk = await _context.MikroTikServers.AsNoTracking()
                .AnyAsync(s => s.Id == defaultServerId.Value && s.NetworkId == networkId.Value);
            if (!serverOk)
            {
                TempData["ErrorMessage"] = "الخادم المحدد غير متاح في الشبكة الحالية.";
                return RedirectToAction(nameof(Index));
            }
        }

        if (file == null || file.Length == 0)
        {
            TempData["ErrorMessage"] = "الرجاء اختيار ملف Excel أو CSV.";
            return RedirectToAction(nameof(Index), new { serverId = defaultServerId });
        }

        string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not (".xlsx" or ".xlsm" or ".csv" or ".txt"))
        {
            TempData["ErrorMessage"] = "صيغة الملف غير مدعومة. استخدم .xlsx أو .csv";
            return RedirectToAction(nameof(Index), new { serverId = defaultServerId });
        }

        if (file.Length > 10 * 1024 * 1024)
        {
            TempData["ErrorMessage"] = "حجم الملف كبير جداً (الحد الأقصى 10 ميجابايت).";
            return RedirectToAction(nameof(Index), new { serverId = defaultServerId });
        }

        try
        {
            await using Stream stream = file.OpenReadStream();
            ProfileExcelImportParseResult parsed = await importService.ParseAsync(
                stream,
                file.FileName,
                networkId.Value,
                defaultServerId);

            if (!parsed.Success || parsed.ImportableCount <= 0)
            {
                TempData["ErrorMessage"] = parsed.Message;
                StoreProfileImportDetails(parsed.Details);
                return RedirectToAction(nameof(Index), new { serverId = defaultServerId });
            }

            Network? selectedNetwork = await _context.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == networkId.Value);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;

            ProfileImportChargeEstimate charge = await _profileImportPricing.CalculateProfileChargeAsync(
                companyNetworkId,
                parsed.ImportableCount);
            if (!charge.HasSufficientBalance)
            {
                TempData["ErrorMessage"] =
                    $"❌ لا يمكن تنفيذ الاستيراد: الرصيد الحالي ({charge.WalletBalance:N2}) أقل من المبلغ المطلوب ({charge.TotalCharge:N2}) ل.س.ج.";
                return RedirectToAction(nameof(Index), new { serverId = defaultServerId });
            }

            decimal vat = await _profileCompanyWallet.ResolveSystemProfileVatPercentageAsync(companyNetworkId);
            ProfileExcelImportResult result = await importService.CommitAsync(parsed.ProfilesToAdd, vat);
            if (result.AddedCount > 0)
            {
                decimal chargedAmount = await _profileCompanyWallet.ChargeCompanyForProfileUnitsAsync(
                    companyNetworkId,
                    user.Id,
                    result.AddedCount,
                    $"خصم استيراد بروفايلات من Excel ({result.AddedCount})");

                string summary =
                    $"{result.Message} تم تخطي {parsed.SkippedCount} وفشل {parsed.FailedCount}." +
                    (chargedAmount > 0m
                        ? $" وتم خصم {chargedAmount:N2} ل.س.ج."
                        : string.Empty);
                TempData["SuccessMessage"] = summary;
            }
            else
            {
                TempData["ErrorMessage"] = result.Message;
            }

            StoreProfileImportDetails(parsed.Details.Concat(result.Details).ToList());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "تعذر استيراد البروفايلات من Excel");
            TempData["ErrorMessage"] = "تعذر استيراد الملف. تحقق من الصيغة والأعمدة ثم أعد المحاولة.";
        }

        return RedirectToAction(nameof(Index), new { serverId = defaultServerId });
    }

    private void StoreProfileImportDetails(List<string> details)
    {
        if (details.Count == 0)
        {
            return;
        }

        TempData["WarningMessage"] = string.Join(" | ", details.Take(20));
    }
}
