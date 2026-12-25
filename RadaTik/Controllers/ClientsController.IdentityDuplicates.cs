using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Clients;

namespace RadaTik.Controllers
{
    public partial class ClientsController
    {
        /// <summary>
        /// تقرير محاسبي/تشغيلي: تكرارات الجوال ورقم المشترك (SID) داخل نطاق الشركة الحالية.
        /// </summary>
        [HttpGet]
        [Authorize(Roles = "NetworkAdministrator,CompanyEmployee,Employee,SystemAdministrator")]
        public async Task<IActionResult> DuplicateIdentities(CancellationToken cancellationToken)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (!networkId.HasValue)
            {
                TempData["Error"] = "اختر شبكة أولاً لعرض تقرير التكرارات.";
                return RedirectToAction(nameof(Index));
            }

            IClientPhoneDuplicateService phoneDup =
                HttpContext.RequestServices.GetRequiredService<IClientPhoneDuplicateService>();
            IReadOnlyList<ClientIdentityDuplicateGroup> groups =
                await phoneDup.ListCompanyDuplicatesAsync(networkId.Value, cancellationToken);

            ViewData["Title"] = "تقرير تكرار الهوية (جوال / SID)";
            return View("~/Areas/CompanyAdmin/Views/Clients/DuplicateIdentities.cshtml", groups);
        }
    }
}
