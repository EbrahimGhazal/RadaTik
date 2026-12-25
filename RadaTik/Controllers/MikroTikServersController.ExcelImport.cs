using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.MikroTik;
using RadaTik.Services.SystemAdminPricing;

namespace RadaTik.Controllers;

public partial class MikroTikServersController
{
    /// <summary>تنزيل قالب Excel لاستيراد خوادم MikroTik.</summary>
    [HttpGet]
    [RequirePermission("MikroTikServers.Create")]
    public IActionResult DownloadMikroTikServerExcelImportTemplate(
        [FromServices] IMikroTikServerExcelImportService importService)
    {
        byte[] bytes = importService.BuildTemplateWorkbook();
        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "قالب_استيراد_خوادم_مايكروتك.xlsx");
    }

    /// <summary>تصدير خوادم MikroTik إلى Excel بنفس أعمدة الاستيراد.</summary>
    [HttpGet]
    [RequirePermission("MikroTikServers.View")]
    public async Task<IActionResult> ExportToExcel(
        int? selectedNetworkId,
        [FromServices] IMikroTikServerExcelImportService importService)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        List<Network> networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
        if (!networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction(nameof(Index));
        }

        HashSet<int> accessibleNetworkIds = networks.Select(n => n.Id).ToHashSet();
        bool showAllNetworks = selectedNetworkId.HasValue && selectedNetworkId.Value == 0;
        int effectiveNetworkId = selectedNetworkId.HasValue && selectedNetworkId.Value > 0
            ? selectedNetworkId.Value
            : networkId.Value;

        List<int> exportNetworkIds;
        if (showAllNetworks)
        {
            exportNetworkIds = accessibleNetworkIds.ToList();
        }
        else
        {
            if (!accessibleNetworkIds.Contains(effectiveNetworkId))
            {
                TempData["Error"] = "الشبكة المحددة غير متاحة لك.";
                return RedirectToAction(nameof(Index));
            }

            exportNetworkIds = [effectiveNetworkId];
        }

        byte[] bytes = await importService.BuildExportWorkbookAsync(exportNetworkIds);
        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"خوادم_مايكروتك_{DateTime.Now:yyyyMMdd}.xlsx");
    }

    /// <summary>استيراد خوادم MikroTik جديدة من ملف Excel/CSV.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("MikroTikServers.Create")]
    public async Task<IActionResult> ImportFromExcel(
        IFormFile? file,
        int? targetNetworkId,
        [FromServices] IMikroTikServerExcelImportService importService)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? currentNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (user == null || !currentNetworkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction(nameof(Index));
        }

        int selectedNetworkId = targetNetworkId is > 0 ? targetNetworkId.Value : currentNetworkId.Value;
        bool hasAccess = await NetworkHelper.IsNetworkAccessibleAsync(
            HttpContext, _context, user, selectedNetworkId);
        if (!hasAccess)
        {
            TempData["Error"] = "الشبكة المحددة غير متاحة لك.";
            return RedirectToAction(nameof(Index));
        }

        if (file == null || file.Length == 0)
        {
            TempData["Error"] = "الرجاء اختيار ملف Excel أو CSV.";
            return RedirectToAction(nameof(Index), new { selectedNetworkId });
        }

        string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not (".xlsx" or ".xlsm" or ".csv" or ".txt"))
        {
            TempData["Error"] = "صيغة الملف غير مدعومة. استخدم .xlsx أو .csv";
            return RedirectToAction(nameof(Index), new { selectedNetworkId });
        }

        if (file.Length > 10 * 1024 * 1024)
        {
            TempData["Error"] = "حجم الملف كبير جداً (الحد الأقصى 10 ميجابايت).";
            return RedirectToAction(nameof(Index), new { selectedNetworkId });
        }

        try
        {
            await using Stream stream = file.OpenReadStream();
            MikroTikServerExcelImportParseResult parsed = await importService.ParseAsync(
                stream,
                file.FileName,
                selectedNetworkId);

            if (!parsed.Success || parsed.ImportableCount <= 0)
            {
                TempData["Error"] = parsed.Message;
                StoreServerImportDetails(parsed.Details);
                return RedirectToAction(nameof(Index), new { selectedNetworkId });
            }

            (FeaturePricing? initialServerPricing, FeaturePricing? renewalServerPricing) =
                await GetServerPricingSettingsAsync();
            RecurringPricingPolicy recurringPolicy =
                RecurringPricingPolicyCodec.ReadFromPricings(initialServerPricing, renewalServerPricing);

            Network? selectedNetwork = await _context.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == selectedNetworkId);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId;
            List<int> scopeNetworkIds = await _context.Networks
                .AsNoTracking()
                .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
                .Select(n => n.Id)
                .ToListAsync();

            int currentServersCount = await _context.MikroTikServers
                .AsNoTracking()
                .CountAsync(s => s.IsActive && s.NetworkId.HasValue && scopeNetworkIds.Contains(s.NetworkId.Value));

            decimal oneTimeUnit = initialServerPricing != null
                ? WalletMath.CeilSyp(initialServerPricing.AmountSYP)
                : 0m;

            int chargeableCount = 0;
            for (int i = 0; i < parsed.ImportableCount; i++)
            {
                if (currentServersCount + i >= recurringPolicy.FreeInitialUnits)
                {
                    chargeableCount++;
                }
            }

            decimal totalCharge = oneTimeUnit * chargeableCount;
            if (chargeableCount > 0)
            {
                if (initialServerPricing == null || initialServerPricing.BillingPeriod != PricingBillingPeriod.OneTime
                    || renewalServerPricing == null || renewalServerPricing.BillingPeriod == PricingBillingPeriod.OneTime)
                {
                    TempData["Error"] = AppMessages.PricingNotConfigured;
                    return RedirectToAction(nameof(Index), new { selectedNetworkId });
                }

                Network? companyNetwork = await _context.Networks
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == companyNetworkId && n.ParentNetworkId == null);
                if (companyNetwork == null)
                {
                    TempData["Error"] = "تعذر تحديد حساب الشركة الرئيسي.";
                    return RedirectToAction(nameof(Index), new { selectedNetworkId });
                }

                if (totalCharge > 0 && companyNetwork.Balance < totalCharge)
                {
                    TempData["Error"] =
                        $"❌ لا يمكن تنفيذ الاستيراد: الرصيد الحالي ({companyNetwork.Balance:N2}) أقل من المبلغ المطلوب ({totalCharge:N2}) ل.س.ج لـ {chargeableCount} سيرفر مدفوع.";
                    return RedirectToAction(nameof(Index), new { selectedNetworkId });
                }
            }

            MikroTikServerExcelImportResult result = await importService.CommitAsync(
                parsed.ServersToAdd,
                selectedNetworkId,
                user.Id);

            string summary =
                $"{result.Message} تم تخطي {parsed.SkippedCount} وفشل {parsed.FailedCount}." +
                (chargeableCount > 0 && result.AddedCount > 0
                    ? $" (تقدير الخصم: {SyrianCurrencyHelper.FormatNew(totalCharge)} ل.س.ج لـ {chargeableCount} سيرفر)."
                    : string.Empty);

            TempData[result.AddedCount > 0 ? "Success" : "Error"] = summary;
            StoreServerImportDetails(parsed.Details.Concat(result.Details).ToList());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "تعذر استيراد خوادم MikroTik من Excel");
            TempData["Error"] = "تعذر استيراد الملف. تحقق من الصيغة والأعمدة ثم أعد المحاولة.";
        }

        return RedirectToAction(nameof(Index), new { selectedNetworkId });
    }

    private void StoreServerImportDetails(List<string> details)
    {
        if (details.Count == 0)
        {
            return;
        }

        TempData["ImportMikroTikServerWarnings"] = string.Join(" | ", details.Take(20));
    }
}
