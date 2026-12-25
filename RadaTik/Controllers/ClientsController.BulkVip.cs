using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Clients;

namespace RadaTik.Controllers;

public partial class ClientsController
{
    /// <summary>
    /// تعيين أو إلغاء VIP لمجموعة مشتركين محددين.
    /// ميزة الفوترة (حسم/مجاني) لمدير الشبكة ومدير النظام فقط.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy")]
    [RequirePermission("Clients.ManageVip")]
    public async Task<IActionResult> BulkSetVipJson(
        bool isVip,
        int[]? clientIds = null,
        string? vipNote = null,
        int? vipBenefitKind = null,
        decimal? vipDiscountPercent = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, status = "NetworkRequired", message = "يرجى تحديد شبكة أولاً" });
        }

        bool canEditBenefits = User.IsInRole(RoleNames.NetworkAdministrator)
            || User.IsInRole(RoleNames.SystemAdministrator);

        ClientVipBenefitKind? benefitKind = null;
        decimal? discountPercent = null;
        if (isVip && canEditBenefits)
        {
            ClientVipBenefitKind parsed = vipBenefitKind is int raw
                && Enum.IsDefined(typeof(ClientVipBenefitKind), raw)
                    ? (ClientVipBenefitKind)raw
                    : ClientVipBenefitKind.Discount;
            if (parsed == ClientVipBenefitKind.None)
            {
                parsed = ClientVipBenefitKind.Discount;
            }

            benefitKind = parsed;
            if (parsed == ClientVipBenefitKind.Discount)
            {
                discountPercent = vipDiscountPercent ?? 0m;
            }
            else
            {
                discountPercent = 0m;
            }
        }

        try
        {
            BulkFreezeClientsResult result = await _app.Lifecycle.BulkSetVipAsync(
                networkId.Value,
                clientIds,
                isVip,
                vipNote,
                benefitKind,
                discountPercent,
                applyBenefits: canEditBenefits && isVip);

            return Json(new
            {
                success = result.Success,
                status = result.Success
                    ? (result.FailedCount > 0 || result.NotFoundCount > 0 ? "PartialSuccess" : "Success")
                    : "Failed",
                message = result.Message,
                requestedCount = result.RequestedCount,
                succeededCount = result.SucceededCount,
                failedCount = result.FailedCount,
                notFoundCount = result.NotFoundCount,
                errors = result.Errors,
                isVip
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "خطأ في التعيين الجماعي لـ VIP");
            return Json(new
            {
                success = false,
                status = "Error",
                message = "تعذر حفظ إعدادات VIP. حاول مرة أخرى."
            });
        }
    }
}
