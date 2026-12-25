using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Models.Business;
using global::RadaTik.Services;
using global::RadaTik.Services.PricingPreview;
using global::RadaTik.ViewModels.Admin;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class AdminController
{
    public async Task<IActionResult> DeleteEmployee(string id, string? returnUrl = null)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

        if (currentUser == null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        ApplicationUser? user = await _userManager.Users.FirstOrDefaultAsync(u => u.Id == id && u.NetworkId == networkId.Value);
        if (user == null)
        {
            return NotFound();
        }

        if (!await _userManager.IsInRoleAsync(user, RoleNames.CompanyEmployee) &&
            !await _userManager.IsInRoleAsync(user, RoleNames.EmployeeLegacy))
        {
            return Forbid();
        }

        DeleteEmployeeViewModel vm = new DeleteEmployeeViewModel
        {
            Id = user.Id,
            UserName = user.UserName ?? "",
            FullName = user.FullName,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            IsActive = user.IsActive,
            ReturnUrl = returnUrl
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteEmployeeConfirmed(DeleteEmployeeViewModel model)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

        if (currentUser == null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        ApplicationUser? user = await _userManager.Users.FirstOrDefaultAsync(u => u.Id == model.Id && u.NetworkId == networkId.Value);
        if (user == null)
        {
            return NotFound();
        }

        if (!await _userManager.IsInRoleAsync(user, RoleNames.CompanyEmployee) &&
            !await _userManager.IsInRoleAsync(user, RoleNames.EmployeeLegacy))
        {
            return Forbid();
        }

        using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync();
        try
        {
            // إزالة صلاحيات الموظف أولاً (لتفادي مشاكل FK إذا لم تكن Cascade)
            try
            {
                IQueryable<UserPermission> perms = _context.UserPermissions.Where(up => up.UserId == user.Id);
                _context.UserPermissions.RemoveRange(perms);
                await _context.SaveChangesAsync();
            }
            catch
            {
                // ignore
            }

            IdentityResult result = await _userManager.DeleteAsync(user);
            if (!result.Succeeded)
            {
                foreach (IdentityError err in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, err.Description);
                }
                await tx.RollbackAsync();
                return View(model);
            }

            await tx.CommitAsync();

            TempData["Success"] = AppMessages.OperationSuccess;
            if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            {
                return Redirect(model.ReturnUrl);
            }
            return RedirectToAction("Index", new { type = "employees" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "خطأ أثناء حذف الموظف");
            try { await tx.RollbackAsync(); } catch { }
            TempData["Error"] = "حدث خطأ أثناء حذف الموظف";
            return View(model);
        }
    }
}
