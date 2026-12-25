using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Clients;

namespace RadaTik.Controllers
{
    public partial class ClientsController : Controller
    {
        /// <summary>تنزيل قالب Excel لاستيراد معلومات المشتركين.</summary>
        [HttpGet]
        [Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.CompanyEmployee},{RoleNames.EmployeeLegacy}")]
        [RequirePermission("Clients.ImportInfo")]
        public IActionResult DownloadClientInfoImportTemplate()
        {
            byte[] bytes = _app.InfoFileImport.BuildTemplateWorkbook();
            return File(
                bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "قالب_استيراد_معلومات_المشتركين.xlsx");
        }

        /// <summary>
        /// حماية من فتح رابط POST مباشرة بعد الاستيراد (صفحة فارغة).
        /// </summary>
        [HttpGet]
        [Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.CompanyEmployee},{RoleNames.EmployeeLegacy}")]
        [RequirePermission("Clients.ImportInfo")]
        public IActionResult ImportClientInfoFromFile()
        {
            TempData["Info"] = "لاستيراد معلومات المشتركين اختر الملف من زر «استيراد معلومات المشتركين من ملف» في قائمة العملاء.";
            return RedirectToRoute("networkManager-clients", new { action = "Index" });
        }

        /// <summary>استيراد معلومات المشتركين من ملف Excel/CSV وتحديث الحقول المتوفرة فقط.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.CompanyEmployee},{RoleNames.EmployeeLegacy}")]
        [RequirePermission("Clients.ImportInfo")]
        public async Task<IActionResult> ImportClientInfoFromFile(IFormFile? file)
        {
            (bool ok, string message, string? details, string status) = await RunClientInfoImportAsync(file);
            ApplyClientInfoImportTempData(ok, message, details, status);
            return RedirectToRoute("networkManager-clients", new { action = "Index" });
        }

        /// <summary>استيراد معلومات المشتركين عبر AJAX مع إشعار نجاح/فشل واضح.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.CompanyEmployee},{RoleNames.EmployeeLegacy}")]
        [RequirePermission("Clients.ImportInfo")]
        public async Task<IActionResult> ImportClientInfoFromFileJson(IFormFile? file)
        {
            (bool ok, string message, string? details, string status) = await RunClientInfoImportAsync(file);
            return Json(new
            {
                success = ok,
                status,
                message,
                details
            });
        }

        private async Task<(bool Ok, string Message, string? Details, string Status)> RunClientInfoImportAsync(IFormFile? file)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (!networkId.HasValue)
            {
                return (false, "يرجى تحديد شبكة أولاً", null, "NetworkRequired");
            }

            if (file == null || file.Length == 0)
            {
                return (false, "الرجاء اختيار ملف Excel أو CSV.", null, "NoFile");
            }

            string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext is not (".xlsx" or ".xlsm" or ".csv" or ".txt"))
            {
                return (false, "صيغة الملف غير مدعومة. استخدم .xlsx أو .csv", null, "InvalidFormat");
            }

            if (file.Length > 10 * 1024 * 1024)
            {
                return (false, "حجم الملف كبير جداً (الحد الأقصى 10 ميجابايت).", null, "FileTooLarge");
            }

            try
            {
                await using Stream stream = file.OpenReadStream();
                ClientInfoFileImportResult result = await _app.InfoFileImport.ImportAsync(
                    stream,
                    file.FileName,
                    networkId.Value);

                string? details = null;
                if (result.Details.Count > 0)
                {
                    // تقليم التفاصيل حتى لا تنفجر كوكي TempData عند المسار التقليدي
                    details = string.Join(" | ", result.Details.Take(12));
                    if (details.Length > 1200)
                    {
                        details = details[..1200] + "…";
                    }
                }

                if (!result.Success || result.FailedCount > 0 && result.UpdatedCount == 0)
                {
                    return (false, result.Message, details, "Failed");
                }

                if (result.UpdatedCount > 0)
                {
                    return (true, result.Message, details, "Success");
                }

                return (true, result.Message, details, "Info");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ في استيراد معلومات المشتركين من ملف");
                return (false, "تعذر استيراد الملف. تحقق من الصيغة والمحاولة مرة أخرى.", null, "Error");
            }
        }

        private void ApplyClientInfoImportTempData(bool ok, string message, string? details, string status)
        {
            if (ok && status == "Success")
            {
                TempData["Success"] = message;
            }
            else if (!ok)
            {
                TempData["Error"] = message;
            }
            else
            {
                TempData["Info"] = message;
            }

            if (!string.IsNullOrWhiteSpace(details))
            {
                TempData["ClientInfoImportDetails"] = details;
            }
        }
    }
}
