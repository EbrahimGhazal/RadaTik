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

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditEmployee(EditEmployeeViewModel model)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

        if (currentUser == null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        if (!ModelState.IsValid)
        {
            await LoadEmployeePermissionMatrixAsync(networkId.Value);
            return View(model);
        }

        if (!ValidateEmployeeDepartmentSelection(model.Department, model.SelectedPermissionIds, nameof(model.Department)))
        {
            await LoadEmployeePermissionMatrixAsync(networkId.Value);
            return View(model);
        }

        ApplicationUser? user = await _userManager.Users.FirstOrDefaultAsync(u => u.Id == model.Id && u.NetworkId == networkId.Value);
        if (user == null)
        {
            return NotFound();
        }

        // تحقق من تكرار اسم المستخدم
        string newUserName = (model.UserName ?? string.Empty).Trim();
        ApplicationUser? existing = await _userManager.FindByNameAsync(newUserName);
        if (existing != null && existing.Id != user.Id)
        {
            ModelState.AddModelError(nameof(model.UserName), "اسم المستخدم مستخدم مسبقاً");
            await LoadEmployeePermissionMatrixAsync(networkId.Value);
            return View(model);
        }

        using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync();
        try
        {
            user.UserName = newUserName;
            user.Email = (model.Email ?? string.Empty).Trim();
            user.FullName = string.IsNullOrWhiteSpace(model.FullName) ? null : model.FullName.Trim();
            user.PhoneNumber = string.IsNullOrWhiteSpace(model.PhoneNumber) ? null : model.PhoneNumber.Trim();
            user.IsActive = model.IsActive;
            user.EmployeeDepartment = await ResolveEmployeeDepartmentForSaveAsync(
                model.Department,
                model.SelectedPermissionIds,
                networkId.Value);
            user.LastUpdated = DateTime.Now;

            IdentityResult updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                foreach (IdentityError err in updateResult.Errors)
                {
                    ModelState.AddModelError(string.Empty, err.Description);
                }
                await tx.RollbackAsync();
                await LoadEmployeePermissionMatrixAsync(networkId.Value);
                return View(model);
            }

            // تغيير كلمة المرور (اختياري)
            if (!string.IsNullOrWhiteSpace(model.NewPassword))
            {
                string token = await _userManager.GeneratePasswordResetTokenAsync(user);
                IdentityResult resetResult = await _userManager.ResetPasswordAsync(user, token, model.NewPassword);
                if (!resetResult.Succeeded)
                {
                    foreach (IdentityError err in resetResult.Errors)
                    {
                        ModelState.AddModelError(string.Empty, err.Description);
                    }
                    await tx.RollbackAsync();
                    await LoadEmployeePermissionMatrixAsync(networkId.Value);
                    return View(model);
                }
            }

            // تحديث الصلاحيات
            try
            {
                List<int> selectedIds = (model.SelectedPermissionIds ?? [])
                    .Distinct()
                    .ToList();

                IQueryable<UserPermission> existingPerms = _context.UserPermissions.Where(up => up.UserId == user.Id);
                _context.UserPermissions.RemoveRange(existingPerms);
                await _context.SaveChangesAsync();

                if (selectedIds.Count > 0)
                {
                    List<int> validIds = await GetAllowedPermissionIdsAsync(networkId.Value, selectedIds);

                    if (validIds.Count > 0)
                    {
                        _context.UserPermissions.AddRange(validIds.Select(pid => new UserPermission
                        {
                            UserId = user.Id,
                            PermissionId = pid,
                            CreatedAt = DateTime.Now
                        }));
                        await _context.SaveChangesAsync();
                    }
                }
            }
            catch
            {
                TempData["Error"] = "تم تحديث بيانات المستخدم لكن تعذر حفظ/تحديث الصلاحيات. تأكد من تطبيق الهجرات (migrations).";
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
            _logger.LogError(ex, "خطأ أثناء تعديل بيانات المستخدم");
            try { await tx.RollbackAsync(); } catch { }
            TempData["Error"] = "حدث خطأ أثناء حفظ التغييرات";
            await LoadEmployeePermissionMatrixAsync(networkId.Value);
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleEmployeeStatus(string id, string? returnUrl = null)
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

        user.IsActive = !user.IsActive;
        user.LastUpdated = DateTime.Now;
        IdentityResult result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            TempData["Error"] = "تعذر تحديث حالة المستخدم";
        }
        else
        {
            TempData["Success"] = user.IsActive ? "تم تفعيل حساب المستخدم" : "تم تجميد حساب المستخدم";
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }
        return RedirectToAction("Index", new { type = "employees" });
    }
}
