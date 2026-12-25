using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Areas.SystemAdmin.ViewModels;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.Services.SystemAdminPricing;

namespace RadaTik.Areas.SystemAdmin.Controllers
{

    public partial class ServiceCatalogController
    {

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveAllPricing()
        {
            ServiceCatalogSaveViewModel model = ServiceCatalogFormParser.Parse(Request.Form);
            List<string> errors = [];

            (string HandlerKey, RecurringPricingFormSection Section)[] recurringSections =
            [
                (RecurringPricingHandlerKeys.Networks, model.Network),
                (RecurringPricingHandlerKeys.Servers, model.Server),
                (RecurringPricingHandlerKeys.Sectors, model.Sector),
                (RecurringPricingHandlerKeys.Receivers, model.Receiver),
                (RecurringPricingHandlerKeys.Clients, model.Client),
                (RecurringPricingHandlerKeys.Users, model.User),
                (RecurringPricingHandlerKeys.SpeedProfiles, model.SpeedProfile),
                (RecurringPricingHandlerKeys.Warehouse, model.Warehouse),
                (RecurringPricingHandlerKeys.MoneyDiary, model.MoneyDiary),
                (RecurringPricingHandlerKeys.Payroll, model.Payroll),
                (RecurringPricingHandlerKeys.Erp, model.Erp),
                (RecurringPricingHandlerKeys.MikroTikProgramming, model.MikroTikProgramming)
            ];

            foreach ((string handlerKey, RecurringPricingFormSection section) in recurringSections)
            {
                if (!_recurringPricingHandlerResolver.TryResolve(handlerKey, out IRecurringServicePricingHandler? handler) || handler == null)
                {
                    errors.Add($"تعذر تحميل معالج التسعير للخدمة: {handlerKey}.");
                    continue;
                }

                RecurringPricingUpdateResult result = await handler.UpdateAsync(new RecurringPricingUpdateInput
                {
                    InitialPriceSyp = section.InitialPriceSyp,
                    RenewalBillingPeriod = section.RenewalBillingPeriod,
                    RenewalPricePerUnitSyp = section.RenewalPricePerUnitSyp,
                    FreeInitialUnits = section.FreeInitialUnits,
                    FreeRenewalUnits = section.FreeRenewalUnits
                });

                if (!result.Success)
                {
                    errors.Add(result.Message);
                }
            }

            if (!_standalonePricingHandlerResolver.TryResolveReport(out IReportPricingHandler? reportHandler) || reportHandler == null)
            {
                errors.Add("تعذر تحميل معالج تسعير التقارير.");
            }
            else
            {
                StandalonePricingUpdateResult reportResult = await reportHandler.UpdateAsync(model.ReportInitialPriceSyp);
                if (!reportResult.Success)
                {
                    errors.Add(reportResult.Message);
                }
            }

            if (!_standalonePricingHandlerResolver.TryResolveMaintenanceCommission(out IMaintenanceCommissionPricingHandler? maintenanceHandler) || maintenanceHandler == null)
            {
                errors.Add("تعذر تحميل معالج عمولة الصيانة.");
            }
            else
            {
                StandalonePricingUpdateResult maintenanceResult = await maintenanceHandler.UpdateAsync(
                    model.MaintenanceCommissionMode,
                    model.MaintenanceCommissionValue);
                if (!maintenanceResult.Success)
                {
                    errors.Add(maintenanceResult.Message);
                }
            }

            if (!_standalonePricingHandlerResolver.TryResolveProfileTax(out IProfileTaxPricingHandler? taxHandler) || taxHandler == null)
            {
                errors.Add("تعذر تحميل معالج ضريبة سعر البروفايل.");
            }
            else
            {
                StandalonePricingUpdateResult taxResult = await taxHandler.UpdateAsync(model.ProfileTaxPercentage);
                if (!taxResult.Success)
                {
                    errors.Add(taxResult.Message);
                }
            }

            if (errors.Count > 0)
            {
                TempData["Error"] = string.Join(" ", errors.Distinct());
                return RedirectToAction(nameof(Index));
            }

            TempData["Success"] = AppMessages.OperationSuccess;
            return RedirectToAction(nameof(Index), new { saved = 1 });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string key, string displayName, string? description = null, string? iconClass = null, bool isActive = true)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(displayName))
            {
                TempData["Error"] = "المفتاح واسم الخدمة مطلوبان.";
                return RedirectToAction(nameof(Index));
            }

            key = key.Trim();
            displayName = displayName.Trim();
            description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
            iconClass = string.IsNullOrWhiteSpace(iconClass) ? null : iconClass.Trim();

            try
            {
                // Prevent collisions with built-in feature keys
                if (!key.StartsWith("CUSTOM:", StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Error"] = "مفتاح الخدمة يجب أن يبدأ بـ CUSTOM: لتجنب التعارض.";
                    return RedirectToAction(nameof(Index));
                }

                bool exists = await _context.SystemServices.AnyAsync(s => s.Key == key);
                if (exists)
                {
                    TempData["Error"] = "يوجد خدمة بنفس المفتاح.";
                    return RedirectToAction(nameof(Index));
                }

                _context.SystemServices.Add(new SystemService
                {
                    Key = key,
                    DisplayName = displayName,
                    Description = description,
                    IconClass = iconClass,
                    IsActive = isActive,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });

                await _context.SaveChangesAsync();
                TempData["Success"] = AppMessages.OperationSuccess;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to create SystemService.");
                TempData["Error"] = "تعذر إضافة الخدمة.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(int id, string displayName, string? description = null, string? iconClass = null, bool isActive = true)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                TempData["Error"] = "اسم الخدمة مطلوب.";
                return RedirectToAction(nameof(Index));
            }

            displayName = displayName.Trim();
            description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
            iconClass = string.IsNullOrWhiteSpace(iconClass) ? null : iconClass.Trim();

            try
            {
                SystemService? row = await _context.SystemServices.FindAsync(id);
                if (row == null)
                {
                    return NotFound();
                }

                row.DisplayName = displayName;
                row.Description = description;
                row.IconClass = iconClass;
                row.IsActive = isActive;
                row.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();

                TempData["Success"] = AppMessages.OperationSuccess;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to update SystemService.");
                TempData["Error"] = "تعذر تحديث الخدمة.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                SystemService? row = await _context.SystemServices.FindAsync(id);
                if (row == null)
                {
                    return NotFound();
                }

                _context.SystemServices.Remove(row);
                await _context.SaveChangesAsync();
                TempData["Success"] = AppMessages.OperationSuccess;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete SystemService.");
                TempData["Error"] = "تعذر حذف الخدمة (قد تكون مستخدمة بالتسعير/الاشتراكات).";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
