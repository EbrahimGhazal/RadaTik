using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Clients;

namespace RadaTik.Controllers
{
    public partial class ClientsController : Controller
    {
        // GET: Clients/MembershipContract/5
        [Authorize(Roles = $"{RoleNames.SystemAdministrator},{RoleNames.NetworkAdministrator}")]
        public async Task<IActionResult> MembershipContract(int id)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            bool canView = await _app.Permission.HasPermissionAsync(User, "Clients.View");
            if (!canView && !User.IsInRole(RoleNames.SystemAdministrator))
            {
                return Forbid();
            }

            int? restrictNetworkId = null;
            if (User.IsInRole(RoleNames.NetworkAdministrator) && !User.IsInRole(RoleNames.SystemAdministrator))
            {
                restrictNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
                if (!restrictNetworkId.HasValue)
                {
                    TempData["Error"] = "يرجى تحديد شبكة أولاً";
                    return RedirectToAction("Index", "Network");
                }
            }

            ClientMembershipContractPageResult page = await _app.Contract.BuildMembershipContractPageAsync(
                id,
                restrictNetworkId);

            if (page.Status == ClientContractPageStatus.NotFound)
            {
                return NotFound();
            }

            if (page.Status == ClientContractPageStatus.RenewalBlocked)
            {
                return RedirectRenewalBlocked(page.ErrorMessage, id);
            }

            IClientMembershipContractAcceptanceService acceptanceSvc =
                HttpContext.RequestServices.GetRequiredService<IClientMembershipContractAcceptanceService>();
            ClientMembershipContractAcceptance? acceptance =
                await acceptanceSvc.GetAcceptanceAsync(id);

            return BindMembershipContractView(page, acceptance);
        }

        [HttpGet]
        [Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.SystemAdministrator}")]
        public async Task<IActionResult> ContractTemplateSettings()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (!networkId.HasValue)
            {
                TempData["Error"] = "يرجى تحديد شبكة أولاً";
                return RedirectToAction(nameof(Index));
            }

            Network? network = await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == networkId.Value);
            if (network == null)
            {
                TempData["Error"] = "تعذر العثور على الشبكة الحالية.";
                return RedirectToAction(nameof(Index));
            }

            ApplyContractTemplateSettingsViewData(await _app.Contract.BuildSettingsPageAsync(network.Id));
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.SystemAdministrator}")]
        public async Task<IActionResult> ContractTemplateSettings(
            string contractTitle,
            string? recordNumber,
            string? licenseNumber,
            string contractBodyTemplate)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (!networkId.HasValue)
            {
                TempData["Error"] = "يرجى تحديد شبكة أولاً";
                return RedirectToAction(nameof(Index));
            }

            Network? network = await _context.Networks.FirstOrDefaultAsync(n => n.Id == networkId.Value);
            if (network == null)
            {
                TempData["Error"] = "تعذر العثور على الشبكة الحالية.";
                return RedirectToAction(nameof(Index));
            }

            ClientContractSettingsSaveCommand command = new()
            {
                ContractTitle = contractTitle ?? string.Empty,
                RecordNumber = recordNumber,
                LicenseNumber = licenseNumber,
                ContractBodyTemplate = contractBodyTemplate ?? string.Empty
            };

            if (string.IsNullOrWhiteSpace(command.ContractTitle))
            {
                ModelState.AddModelError("contractTitle", "عنوان العقد مطلوب.");
            }

            if (string.IsNullOrWhiteSpace(command.ContractBodyTemplate))
            {
                ModelState.AddModelError("contractBodyTemplate", "نص العقد مطلوب.");
            }

            IReadOnlyList<string> unknownVariables = _app.Contract.ValidateTemplateVariables(command.ContractBodyTemplate);
            if (unknownVariables.Count > 0)
            {
                ModelState.AddModelError(
                    "contractBodyTemplate",
                    $"يوجد متغيرات غير معروفة داخل النص: {string.Join(", ", unknownVariables)}");
            }

            if (!ModelState.IsValid)
            {
                ClientContractSettingsSaveResult invalid = _app.Contract.ValidateSettingsSave(network, command);
                ApplyContractTemplateSettingsViewData(invalid.InvalidView!);
                return View();
            }

            try
            {
                await _app.Contract.SaveSettingsAsync(network.Id, command);
                TempData["Success"] = "تم حفظ إعدادات عقد الانضمام بنجاح.";
                return RedirectToAction(nameof(ContractTemplateSettings));
            }
            catch (Exception ex)
            {
                TempData["Error"] = "تعذر حفظ القالب. تأكد من اتصال قاعدة البيانات وأعد المحاولة. "
                    + (ex.InnerException?.Message ?? ex.Message);
                ApplyContractTemplateSettingsViewData(
                    _app.Contract.BuildTemplateSettingsView(
                        network,
                        new ClientContractMeta
                        {
                            ContractTitle = command.ContractTitle,
                            RecordNumber = command.RecordNumber,
                            LicenseNumber = command.LicenseNumber
                        },
                        command.ContractBodyTemplate));
                return View();
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.SystemAdministrator}")]
        public async Task<IActionResult> ResetContractTemplateToDefault()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (!networkId.HasValue)
            {
                TempData["Error"] = "يرجى تحديد شبكة أولاً";
                return RedirectToAction(nameof(Index));
            }

            await _app.Contract.ResetTemplateToDefaultAsync(networkId.Value);
            TempData["Success"] = "تمت إعادة ضبط نص العقد إلى القالب الافتراضي.";
            return RedirectToAction(nameof(ContractTemplateSettings));
        }

        private IActionResult BindMembershipContractView(
            ClientMembershipContractPageResult page,
            ClientMembershipContractAcceptance? acceptance = null)
        {
            ApplyContractPrintViewData(page.PrintView!);
            if (acceptance != null)
            {
                ViewBag.ContractIsElectronicallySigned = true;
                ViewBag.ContractSignerFullName = acceptance.SignerFullName;
                ViewBag.ContractSignatureDataUrl = acceptance.SignatureDataUrl;
                ViewBag.ContractAcceptedAtUtc = acceptance.AcceptedAtUtc;
                // Show the signed snapshot body when available.
                ViewBag.ContractBodyHtml = acceptance.ContractBodyHtmlSnapshot;
                ViewBag.ContractTitle = acceptance.ContractTitle;
                ViewBag.ContractDate = acceptance.AcceptedAtUtc;
            }
            else
            {
                ViewBag.ContractIsElectronicallySigned = false;
            }

            return View(page.Client);
        }

        private IActionResult RedirectRenewalBlocked(string? message, int clientId)
        {
            TempData["Error"] = message;
            return RedirectToAction(nameof(Details), new { id = clientId });
        }
    }
}
