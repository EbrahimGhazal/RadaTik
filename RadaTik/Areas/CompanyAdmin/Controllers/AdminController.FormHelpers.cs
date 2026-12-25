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
    private async Task ReloadCreateEmployeeViewAsync(int networkId, int wizardStep)
    {
        await LoadEmployeePermissionMatrixAsync(networkId);
        await LoadEmployeeCopySourcesAsync(networkId);
        await LoadEmployeeCreatePricingNoteAsync(networkId);
        ViewBag.EmployeePasswordMinLength = StrongPasswordRules.MinimumLength;
        ViewBag.WizardInitialStep = wizardStep;
    }

    private void ApplyAccountValidationToModelState(CreateEmployeeAccountValidationResult validation)
    {
        foreach (KeyValuePair<string, List<string>> kvp in validation.FieldErrors)
        {
            foreach (string message in kvp.Value)
            {
                ModelState.AddModelError(kvp.Key, message);
            }
        }

        foreach (string message in validation.GeneralErrors)
        {
            ModelState.AddModelError(string.Empty, message);
        }
    }

    private static object ToAccountValidationJson(CreateEmployeeAccountValidationResult validation)
    {
        return new
        {
            isValid = validation.IsValid,
            fieldErrors = validation.FieldErrors.ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value.ToArray()),
            generalErrors = validation.GeneralErrors.ToArray()
        };
    }

    private void MapIdentityErrorToModelState(IdentityError error)
    {
        string field = error.Code switch
        {
            "DuplicateUserName" or "InvalidUserName" => nameof(CreateEmployeeViewModel.UserName),
            "DuplicateEmail" or "InvalidEmail" => nameof(CreateEmployeeViewModel.Email),
            "PasswordTooShort" or "PasswordRequiresDigit" or "PasswordRequiresLower" or
            "PasswordRequiresUpper" or "PasswordRequiresNonAlphanumeric" or "PasswordRequiresUniqueChars"
                => nameof(CreateEmployeeViewModel.Password),
            _ => string.Empty
        };

        ModelState.AddModelError(field, error.Description);
    }

    private int ResolveWizardStepFromModelState()
    {
        static bool HasFieldError(Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary modelState, string key) =>
            modelState.TryGetValue(key, out Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateEntry? entry) &&
            entry?.Errors.Count > 0;

        if (HasFieldError(ModelState, nameof(CreateEmployeeViewModel.Department)))
        {
            return 2;
        }

        string[] step1Keys =
        [
            nameof(CreateEmployeeViewModel.UserName),
            nameof(CreateEmployeeViewModel.Email),
            nameof(CreateEmployeeViewModel.Password),
            nameof(CreateEmployeeViewModel.ConfirmPassword),
            nameof(CreateEmployeeViewModel.PhoneNumber)
        ];

        if (step1Keys.Any(key => HasFieldError(ModelState, key)))
        {
            return 1;
        }

        return 4;
    }

    private async Task LoadEmployeePermissionMatrixAsync(int selectedNetworkId)
    {
        try
        {
            HashSet<string> enabledFeatureKeys = await GetEnabledFeatureKeysAsync(selectedNetworkId);
            List<Permission> allPermissions = await _context.Permissions.AsNoTracking().ToListAsync();
            List<EmployeeServicePermissionUiRow> rows = EmployeeServicePermissionMatrix.BuildRows(enabledFeatureKeys, allPermissions);
            ViewBag.EmployeeServicePermissionRows = rows;
            ViewBag.EmployeeDepartmentTemplates = EmployeeDepartmentTemplates.GetUiItems();
            ViewBag.EmployeeDepartmentGroups = EmployeeDepartmentTemplates.GetUiGroups();
            ViewBag.EmployeeDepartmentTemplatesJson = EmployeeDepartmentTemplates.BuildTemplatesJson(enabledFeatureKeys, allPermissions);
        }
        catch
        {
            ViewBag.EmployeeServicePermissionRows = new List<EmployeeServicePermissionUiRow>();
            ViewBag.EmployeeDepartmentTemplates = EmployeeDepartmentTemplates.GetUiItems();
            ViewBag.EmployeeDepartmentGroups = EmployeeDepartmentTemplates.GetUiGroups();
            ViewBag.EmployeeDepartmentTemplatesJson = "[]";
        }
    }

    private async Task LoadEmployeeCopySourcesAsync(int selectedNetworkId)
    {
        try
        {
            List<ApplicationUser> networkUsers = await _context.Users
                .AsNoTracking()
                .Where(u => u.NetworkId == selectedNetworkId)
                .OrderBy(u => u.FullName)
                .ThenBy(u => u.UserName)
                .ToListAsync();

            List<object> sources = new List<object>();
            foreach (ApplicationUser u in networkUsers)
            {
                if (u.Id == null)
                {
                    continue;
                }

                IList<string> roles = await _userManager.GetRolesAsync(u);
                if (!roles.Contains(RoleNames.CompanyEmployee) && !roles.Contains(RoleNames.EmployeeLegacy))
                {
                    continue;
                }

                List<int> permissionIds = await _context.UserPermissions
                    .AsNoTracking()
                    .Where(up => up.UserId == u.Id)
                    .Select(up => up.PermissionId)
                    .Distinct()
                    .ToListAsync();

                if (permissionIds.Count == 0 && u.EmployeeDepartment == EmployeeDepartment.None)
                {
                    continue;
                }

                int deptInt = (int)u.EmployeeDepartment;
                if (deptInt == (int)EmployeeDepartment.None && permissionIds.Count > 0)
                {
                    deptInt = (int)EmployeeDepartment.Custom;
                }

                string labelName = !string.IsNullOrWhiteSpace(u.FullName) ? u.FullName.Trim() : (u.UserName ?? u.Id);
                string deptName = EmployeeDepartmentTemplates.GetDisplayName((EmployeeDepartment)deptInt);
                sources.Add(new
                {
                    id = u.Id,
                    label = $"{labelName} — {deptName}",
                    department = deptInt,
                    permissionIds
                });
            }

            ViewBag.EmployeeCopySourcesJson = System.Text.Json.JsonSerializer.Serialize(sources);
        }
        catch
        {
            ViewBag.EmployeeCopySourcesJson = "[]";
        }
    }

    private bool ValidateEmployeeDepartmentSelection(
        EmployeeDepartment department,
        List<int>? selectedPermissionIds,
        string fieldName)
    {
        int permCount = (selectedPermissionIds ?? []).Distinct().Count();
        if (department == EmployeeDepartment.None && permCount == 0)
        {
            ModelState.AddModelError(fieldName, "اختر قسم الموظف أو حدّد الصلاحيات يدوياً (تخصيص).");
            return false;
        }

        return true;
    }

    private async Task<EmployeeDepartment> ResolveEmployeeDepartmentForSaveAsync(
        EmployeeDepartment department,
        List<int>? selectedPermissionIds,
        int selectedNetworkId)
    {
        List<int> selected = (selectedPermissionIds ?? []).Distinct().OrderBy(x => x).ToList();
        if (department == EmployeeDepartment.None)
        {
            return selected.Count > 0 ? EmployeeDepartment.Custom : EmployeeDepartment.None;
        }

        if (department == EmployeeDepartment.Custom)
        {
            return EmployeeDepartment.Custom;
        }

        HashSet<string> enabledFeatureKeys = await GetEnabledFeatureKeysAsync(selectedNetworkId);
        List<Permission> allPermissions = await _context.Permissions.AsNoTracking().ToListAsync();
        List<int> templateIds = EmployeeDepartmentTemplates
            .ResolvePermissionIds(department, enabledFeatureKeys, allPermissions)
            .OrderBy(x => x)
            .ToList();

        if (templateIds.Count > 0 && templateIds.SequenceEqual(selected))
        {
            return department;
        }

        return EmployeeDepartment.Custom;
    }

    private async Task LoadEmployeeCreatePricingNoteAsync(int selectedNetworkId)
    {
        try
        {
            Network? selectedNetwork = await _context.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == selectedNetworkId);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId;

            UsageImportChargeEstimate estimate = await _usageChargeService.EstimateImportChargeAsync(
                companyNetworkId,
                PricingChargeUnit.PerUser,
                1);

            ViewBag.EmployeeCreateChargeHasPricing = estimate.HasCharge;
            ViewBag.EmployeeCreateChargeAmount = estimate.RequiredAmountSyp;
            ViewBag.EmployeeCreateChargeWalletBalance = estimate.WalletBalance;

            CreatePricingPreviewResult preview = await _pricingPreviewService.BuildAsync(
                selectedNetworkId,
                FeatureKeys.Users,
                PricingChargeUnit.PerUser,
                PricingPreviewCounterKeys.Employees);
            PricingPreviewViewBagMapper.Apply(ViewData, "EmployeeCreate", preview);

        }
        catch
        {
            ViewBag.EmployeeCreateChargeHasPricing = false;
            ViewBag.EmployeeCreateChargeAmount = 0m;
            ViewBag.EmployeeCreateChargeWalletBalance = 0m;
            PricingPreviewViewBagMapper.Apply(ViewData, "EmployeeCreate", PricingPreviewViewBagMapper.Empty());
        }
    }
}
