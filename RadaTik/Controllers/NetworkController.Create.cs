using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Helpers;
using RadaTik.Constants;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.PricingPreview;
using RadaTik.Services.SystemAdminPricing;
using RadaTik.ViewModels.Network;
using System;
using Microsoft.EntityFrameworkCore.Storage;

namespace RadaTik.Controllers
{

    public partial class NetworkController
    {

        // POST: Network/Create — مدير النظام لا يمكنه إضافة شبكات
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(NetworkViewModel model, IFormFile? logoFile)
        {
            if (User.IsInRole("SystemAdministrator"))
            {
                return Forbid();
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            if (currentUser == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (ImageUploadRules.IsTooLarge(logoFile))
            {
                ModelState.AddModelError(nameof(model.LogoFile), ImageUploadRules.MaxNetworkLogoSizeMessage);
            }
            else if (logoFile is { Length: > 0 } && !ImageUploadRules.IsAllowedLogoImage(logoFile))
            {
                ModelState.AddModelError(nameof(model.LogoFile), ImageUploadRules.UnsupportedLogoImageMessage);
            }

            (FeaturePricing? initialNetworkPricing, FeaturePricing? renewalNetworkPricing) = await GetNetworkPricingSettingsAsync();

            if (!IsNetworkPricingConfigured(initialNetworkPricing, renewalNetworkPricing))
            {
                ModelState.AddModelError(string.Empty, AppMessages.NetworkPricingNotConfigured);
            }

            if (ModelState.IsValid)
            {
                bool isMain = !currentUser.NetworkId.HasValue;
                Network network = new Network
                {
                    Name = model.Name,
                    Governorates = model.Governorates,
                    CreationDate = DateTime.Now,
                    Status = model.Status,
                    Notes = model.Notes,
                    Balance = 0m,
                    ParentNetworkId = currentUser.NetworkId.HasValue ? currentUser.NetworkId.Value : null
                };
                if (isMain)
                {
                    network.ManagerUserId = currentUser.Id;
                }

                // رفع الشعار إذا تم تحميله
                if (logoFile != null && logoFile.Length > 0)
                {
                    string uploadsFolder = Path.Combine(_environment.WebRootPath, "uploads", "networks");
                    if (!Directory.Exists(uploadsFolder))
                    {
                        Directory.CreateDirectory(uploadsFolder);
                    }

                    string uniqueFileName = Guid.NewGuid().ToString() + "_" + logoFile.FileName;
                    string filePath = Path.Combine(uploadsFolder, uniqueFileName);

                    using (FileStream fileStream = new FileStream(filePath, FileMode.Create))
                    {
                        await logoFile.CopyToAsync(fileStream);
                    }

                    network.LogoPath = $"/uploads/networks/{uniqueFileName}";
                }

                RecurringPricingPolicy recurringPolicy = RecurringPricingPolicyCodec.ReadFromPricings(initialNetworkPricing!, renewalNetworkPricing!);
                int companyNetworkIdForBilling = currentUser.NetworkId ?? 0;
                Network? companyNetworkForBilling = default(Network);
                decimal oneTimeChargeAmount = 0m;
                int companyNetworksBeforeCreation = 0;

                if (!isMain)
                {
                    companyNetworkForBilling = await _context.Networks
                        .FirstOrDefaultAsync(n => n.Id == companyNetworkIdForBilling && n.ParentNetworkId == null);

                    if (companyNetworkForBilling == null)
                    {
                        ModelState.AddModelError(string.Empty, "تعذر تحديد حساب الشركة الرئيسي لعملية خصم إنشاء الشبكة.");
                        await PopulateNetworkPricingPreviewAsync(currentUser);
                        return View(model);
                    }

                    companyNetworksBeforeCreation = await _context.Networks
                        .CountAsync(n => n.Id == companyNetworkIdForBilling || n.ParentNetworkId == companyNetworkIdForBilling);
                }
                else
                {
                    companyNetworksBeforeCreation = 0;
                }

                bool shouldChargeNow = companyNetworksBeforeCreation >= recurringPolicy.FreeInitialUnits;
                if (shouldChargeNow)
                {
                    oneTimeChargeAmount = WalletMath.CeilSyp(initialNetworkPricing!.AmountSYP);
                    if (oneTimeChargeAmount < 0)
                    {
                        oneTimeChargeAmount = 0m;
                    }

                    if (!isMain && oneTimeChargeAmount > 0 && companyNetworkForBilling != null && companyNetworkForBilling.Balance < oneTimeChargeAmount)
                    {
                        TempData["WalletTopUpRequired"] = "1";
                        ModelState.AddModelError(
                            string.Empty,
                            $"{AppMessages.InsufficientBalance} يمكنك طلب تغذية الرصيد من صفحة المحفظة قبل إنشاء شبكة إضافية مدفوعة.");
                        await PopulateNetworkPricingPreviewAsync(currentUser);
                        return View(model);
                    }
                }

                try
                {
                    await using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync();

                    // التحقق من عدم وجود شبكة بنفس الاسم
                    Network? existingNetwork = await _context.Networks
                        .FirstOrDefaultAsync(n => n.Name == network.Name);

                    if (existingNetwork != null)
                    {
                        ModelState.AddModelError("Name", "يوجد بالفعل شبكة بهذا الاسم. يرجى اختيار اسم آخر.");
                        await PopulateNetworkPricingPreviewAsync(currentUser);
                        return View(model);
                    }

                    _context.Networks.Add(network);
                    await _context.SaveChangesAsync();

                    // ربط المستخدم بالشبكة الرئيسية (فقط إذا لم يكن لديه شبكة)
                    // ملاحظة: شبكة المستخدم الأساسية تمثل "الشبكة/الشركة الرئيسية"
                    if (!currentUser.NetworkId.HasValue)
                    {
                        currentUser.NetworkId = network.Id;
                        await _userManager.UpdateAsync(currentUser);
                    }

                    // تعيين الشبكة الجديدة في Session (للبدء بالعمل عليها مباشرة)
                    NetworkHelper.SetCurrentNetworkId(HttpContext, network.Id);

                    DateTime now = DateTime.Now;
                    int companyNetworkId = isMain ? network.Id : companyNetworkIdForBilling;

                    if (renewalNetworkPricing != null && renewalNetworkPricing.BillingPeriod != PricingBillingPeriod.OneTime)
                    {
                        try
                        {
                            await EnsureNetworksSubscriptionAsync(
                                companyNetworkId,
                                renewalNetworkPricing.BillingPeriod,
                                now,
                                HttpContext.RequestAborted);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex,
                                "تعذر تهيئة اشتراك خدمة الشبكات للشركة #{NetworkId}",
                                companyNetworkId);
                        }
                    }

                    if (isMain)
                    {
                        try
                        {
                            await CompanySubscriptionBootstrap.SeedActiveSubscriptionsForNewMainCompanyNetworkAsync(
                                _context,
                                _usageSubscriptionChargeService,
                                network.Id,
                                _logger,
                                HttpContext.RequestAborted);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex,
                                "تعذر تهيئة اشتراكات الخدمات الافتراضية للشبكة الرئيسية #{NetworkId}",
                                network.Id);
                        }

                        if (shouldChargeNow && oneTimeChargeAmount > 0)
                        {
                            bool charged = await MainNetworkCreationBilling.TryApplyOneTimeCreationChargeAsync(
                                _context,
                                network.Id,
                                network.Name,
                                NetworksFeatureKey,
                                oneTimeChargeAmount,
                                currentUser.Id,
                                HttpContext.RequestAborted);
                            if (!charged)
                            {
                                TempData["PendingMainNetworkCreationChargeSyp"] = oneTimeChargeAmount.ToString(System.Globalization.CultureInfo.InvariantCulture);
                            }
                        }
                    }
                    else if (companyNetworkForBilling != null && oneTimeChargeAmount > 0)
                    {
                        decimal previousBalance = companyNetworkForBilling.Balance;
                        companyNetworkForBilling.Balance -= oneTimeChargeAmount;

                        _context.NetworkWalletTransactions.Add(new NetworkWalletTransaction
                        {
                            NetworkId = companyNetworkId,
                            Type = NetworkWalletTransactionType.ServiceCharge,
                            SignedAmount = -oneTimeChargeAmount,
                            PreviousBalance = previousBalance,
                            NewBalance = companyNetworkForBilling.Balance,
                            CreatedByUserId = currentUser.Id,
                            CreatedAt = now,
                            Notes = $"إنشاء شبكة إضافية: {network.Name} ({NetworksFeatureKey} / {PricingBillingPeriod.OneTime} / {PricingChargeUnit.PerNetwork})"
                        });
                    }

                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();

                    if (isMain)
                    {
                        TempData["WalletOnboardingStep"] = "1";
                        decimal minRequired = await _fundingService.GetRequiredMinimumSypAsync(HttpContext.RequestAborted);
                        if (minRequired > 0m)
                        {
                            TempData["Success"] =
                                $"تم إنشاء شبكتك بنجاح. الخطوة التالية: طلب تغذية الرصيد بمبلغ لا يقل عن {SyrianCurrencyHelper.FormatNew(minRequired)} ل.س.ج (سعر إنشاء الشركة).";
                        }
                        else
                        {
                            TempData["Success"] =
                                "تم إنشاء شبكتك بنجاح. الخطوة التالية: طلب تغذية الرصيد لاستخدام الخدمات المدفوعة عند الحاجة.";
                        }

                        return RedirectToRoute("networkManager-wallet-topup");
                    }

                    TempData["Success"] = AppMessages.OperationSuccess;
                    return RedirectToAction(nameof(Index));
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogError(ex, "خطأ في حفظ بيانات الشبكة");

                    // التحقق من خطأ التكرار
                    if (ex.InnerException != null && ex.InnerException.Message.Contains("IX_Networks_Name"))
                    {
                        ModelState.AddModelError("Name", "يوجد بالفعل شبكة بهذا الاسم. يرجى اختيار اسم آخر.");
                    }
                    else
                    {
                        ModelState.AddModelError(string.Empty, AppMessages.SaveFailed);
                    }

                    await PopulateNetworkPricingPreviewAsync(currentUser);
                    return View(model);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "خطأ غير متوقع في إنشاء الشبكة");
                    ModelState.AddModelError(string.Empty, AppMessages.UnexpectedError);
                    await PopulateNetworkPricingPreviewAsync(currentUser);
                    return View(model);
                }
            }

            await PopulateNetworkPricingPreviewAsync(currentUser);
            return View(model);
        }

        // POST: Network/Edit/5 — مدير النظام لا يمكنه تعديل بيانات الشبكة
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, NetworkViewModel model, IFormFile? logoFile)
        {
            if (User.IsInRole("SystemAdministrator"))
            {
                return Forbid();
            }

            if (id != model.Id)
            {
                return NotFound();
            }

            if (ImageUploadRules.IsTooLarge(logoFile))
            {
                ModelState.AddModelError(nameof(model.LogoFile), ImageUploadRules.MaxNetworkLogoSizeMessage);
            }
            else if (logoFile is { Length: > 0 } && !ImageUploadRules.IsAllowedLogoImage(logoFile))
            {
                ModelState.AddModelError(nameof(model.LogoFile), ImageUploadRules.UnsupportedLogoImageMessage);
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null || !await NetworkHelper.IsNetworkAccessibleAsync(HttpContext, _context, user, id))
            {
                return Forbid();
            }

            if (ModelState.IsValid)
            {
                Network? network = await _context.Networks.FindAsync(id);
                if (network == null)
                {
                    return NotFound();
                }

                network.Name = model.Name;
                network.Governorates = model.Governorates;
                network.Status = model.Status;
                network.Notes = model.Notes;

                if (network.ParentNetworkId == null)
                {
                    if (model.DefaultUsdToSypExchangeRate.HasValue && model.DefaultUsdToSypExchangeRate.Value > 0m)
                    {
                        network.DefaultUsdToSypExchangeRate = model.DefaultUsdToSypExchangeRate.Value;
                    }

                    network.DefaultMaterialInvoiceCurrency = model.DefaultMaterialInvoiceCurrency;
                    network.VipDiscountPercent = Math.Clamp(model.VipDiscountPercent, 0m, 100m);
                    network.VipGraceDays = Math.Clamp(model.VipGraceDays, 0, 365);
                    network.VipSkipAutoDisable = model.VipSkipAutoDisable;
                }

                // تحديث الشعار إذا تم تحميل ملف جديد
                if (logoFile != null && logoFile.Length > 0)
                {
                    // حذف الشعار القديم إن وجد
                    if (!string.IsNullOrEmpty(network.LogoPath))
                    {
                        string oldFilePath = Path.Combine(_environment.WebRootPath, network.LogoPath.TrimStart('/'));
                        if (System.IO.File.Exists(oldFilePath))
                        {
                            System.IO.File.Delete(oldFilePath);
                        }
                    }

                    // رفع الشعار الجديد
                    string uploadsFolder = Path.Combine(_environment.WebRootPath, "uploads", "networks");
                    if (!Directory.Exists(uploadsFolder))
                    {
                        Directory.CreateDirectory(uploadsFolder);
                    }

                    string uniqueFileName = Guid.NewGuid().ToString() + "_" + logoFile.FileName;
                    string filePath = Path.Combine(uploadsFolder, uniqueFileName);

                    using (FileStream fileStream = new FileStream(filePath, FileMode.Create))
                    {
                        await logoFile.CopyToAsync(fileStream);
                    }

                    network.LogoPath = $"/uploads/networks/{uniqueFileName}";
                }

                try
                {
                    _context.Update(network);
                    await _context.SaveChangesAsync();
                    TempData["Success"] = AppMessages.OperationSuccess;
                    return RedirectToAction(nameof(Index));
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!NetworkExists(network.Id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
            }

            return View(model);
        }
    }
}
