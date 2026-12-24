using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Middleware;
using RadaTik.Services;
using RadaTik.Services.Auth;
using RadaTik.ViewModels.Account;
using RadaTik.ViewModels.CollectionPoints;
using System.Net;
using System.Net.Mail;
using System.Security.Claims;

namespace RadaTik.Controllers
{

    public partial class AccountController
    {
        [Authorize(Roles = RoleNames.NetworkAdministrator)]
        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        [Authorize(Roles = RoleNames.NetworkAdministrator)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);
            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            ApplicationUser user = new ApplicationUser
            {
                UserName = model.UserName,
                Email = model.Email,
                FullName = model.FullName,
                PhoneNumber = model.PhoneNumber,
                CreatedDate = DateTime.UtcNow,
                IsActive = true,
                NetworkId = networkId.Value
            };

            IdentityResult result = await _userManager.CreateAsync(user, model.Password);

            if (result.Succeeded)
            {
                // إضافة الأدوار المحددة
                if (model.Roles != null && model.Roles.Count > 0)
                {
                    foreach (string role in model.Roles)
                    {
                        if (await _userManager.IsInRoleAsync(user, role) == false)
                        {
                            await _userManager.AddToRoleAsync(user, role);
                        }
                    }
                }

                // إذا كان المستخدم نقطة تحصيل مالي، أنشئ حساب نقطة التحصيل تلقائياً
                if (model.Roles != null && model.Roles.Contains(RoleNames.CollectionPoint))
                {
                    CollectionPointAccount? existingAccount = await _context.CollectionPointAccounts.FirstOrDefaultAsync(a => a.UserId == user.Id);
                    if (existingAccount == null)
                    {
                        _context.CollectionPointAccounts.Add(new CollectionPointAccount
                        {
                            UserId = user.Id,
                            NetworkId = networkId.Value,
                            Balance = 0m,
                            CreatedAt = DateTime.UtcNow,
                            UpdatedAt = DateTime.UtcNow
                        });
                        await _context.SaveChangesAsync();
                    }
                }

                _logger.LogInformation($"تم إنشاء حساب جديد للمستخدم {user.UserName}");
                TempData["Success"] = AppMessages.OperationSuccess;
                return RedirectToAction("Index", "Admin");
            }

            foreach (IdentityError error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult RegisterNetworkAdmin()
        {
            string? nativeApp = BindNativeApp(null, null);
            if (nativeApp == NativeAppContext.Collection)
            {
                return RedirectToAction(nameof(RegisterCollectionPoint));
            }

            if (nativeApp is NativeAppContext.Client or NativeAppContext.Employee)
            {
                return RedirectToAction(nameof(Login), new { app = nativeApp });
            }

            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(AbuseProtectionExtensions.PublicFormPolicy)]
        public async Task<IActionResult> RegisterNetworkAdmin(RegisterViewModel model)
        {
            string? nativeApp = BindNativeApp(null, null);
            if (nativeApp == NativeAppContext.Collection)
            {
                return RedirectToAction(nameof(RegisterCollectionPoint));
            }

            if (nativeApp is NativeAppContext.Client or NativeAppContext.Employee)
            {
                return RedirectToAction(nameof(Login), new { app = nativeApp });
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            string requestedUserName = (model.UserName ?? string.Empty).Trim();
            string requestedEmail = (model.Email ?? string.Empty).Trim();
            string requestedPhone = (model.PhoneNumber ?? string.Empty).Trim();
            string requestedPhoneDigits = new string(requestedPhone.Where(char.IsDigit).ToArray());

            model.UserName = requestedUserName;
            model.Email = requestedEmail;
            model.PhoneNumber = requestedPhone;

            string? userNameRuleError = UserNameRules.ValidateOrError(requestedUserName);
            if (userNameRuleError != null)
            {
                ModelState.AddModelError(nameof(model.UserName), userNameRuleError);
            }

            // منع التكرار على حسابات المستخدمين الحالية
            if (!string.IsNullOrWhiteSpace(requestedUserName) && userNameRuleError is null)
            {
                ApplicationUser? existingUserByUserName = await _userManager.FindByNameAsync(requestedUserName);
                if (existingUserByUserName != null)
                {
                    ModelState.AddModelError(nameof(model.UserName), "اسم المستخدم موجود مسبقاً. يرجى اختيار اسم مستخدم آخر.");
                }
            }

            if (!string.IsNullOrWhiteSpace(requestedEmail))
            {
                ApplicationUser? existingUserByEmail = await _userManager.FindByEmailAsync(requestedEmail);
                if (existingUserByEmail != null)
                {
                    ModelState.AddModelError(nameof(model.Email), "البريد الإلكتروني موجود مسبقاً. يرجى استخدام بريد إلكتروني آخر.");
                }
            }

            if (!string.IsNullOrWhiteSpace(requestedPhone))
            {
                List<string> existingUserPhoneNumbers = await _userManager.Users
                    .Where(u => !string.IsNullOrEmpty(u.PhoneNumber))
                    .Select(u => u.PhoneNumber!)
                    .ToListAsync();

                bool hasDuplicatePhone = existingUserPhoneNumbers.Any(phone =>
                {
                    string normalized = phone.Trim();
                    if (string.Equals(normalized, requestedPhone, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    string digits = new string(normalized.Where(char.IsDigit).ToArray());
                    return !string.IsNullOrWhiteSpace(requestedPhoneDigits) &&
                           !string.IsNullOrWhiteSpace(digits) &&
                           digits == requestedPhoneDigits;
                });

                if (hasDuplicatePhone)
                {
                    ModelState.AddModelError(nameof(model.PhoneNumber), "رقم الجوال موجود مسبقاً. يرجى إدخال رقم جوال آخر.");
                }
            }

            // منع التكرار على طلبات مدير الشركة المعلقة/قيد المراجعة
            List<JoinRequest> pendingOrReviewRequests = await _context.JoinRequests
                .Where(r => r.RequestType == JoinRequestType.NetworkAdministrator &&
                            (r.Status == JoinRequestStatus.Pending || r.Status == JoinRequestStatus.UnderReview))
                .ToListAsync();

            if (pendingOrReviewRequests.Any(r => string.Equals((r.Email ?? string.Empty).Trim(), requestedEmail, StringComparison.OrdinalIgnoreCase)))
            {
                ModelState.AddModelError(nameof(model.Email), "يوجد طلب سابق بهذا البريد الإلكتروني. يرجى تعديل البريد الإلكتروني.");
            }

            if (!string.IsNullOrWhiteSpace(requestedPhone))
            {
                bool hasDuplicatePhoneRequest = pendingOrReviewRequests.Any(r =>
                {
                    string phone = (r.PhoneNumber ?? string.Empty).Trim();
                    if (string.Equals(phone, requestedPhone, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    string digits = new string(phone.Where(char.IsDigit).ToArray());
                    return !string.IsNullOrWhiteSpace(requestedPhoneDigits) &&
                           !string.IsNullOrWhiteSpace(digits) &&
                           digits == requestedPhoneDigits;
                });

                if (hasDuplicatePhoneRequest)
                {
                    ModelState.AddModelError(nameof(model.PhoneNumber), "يوجد طلب سابق بهذا الرقم. يرجى تعديل رقم الجوال.");
                }
            }

            if (!string.IsNullOrWhiteSpace(requestedUserName))
            {
                string usernameMarker = $"اسم المستخدم المطلوب: {requestedUserName}";
                bool hasDuplicateUserNameRequest = pendingOrReviewRequests.Any(r =>
                    !string.IsNullOrWhiteSpace(r.Notes) &&
                    r.Notes.Contains(usernameMarker, StringComparison.OrdinalIgnoreCase));

                if (hasDuplicateUserNameRequest)
                {
                    ModelState.AddModelError(nameof(model.UserName), "يوجد طلب سابق بنفس اسم المستخدم. يرجى اختيار اسم مستخدم آخر.");
                }
            }

            if (!ModelState.IsValid)
            {
                bool onlyUserNameFormatError =
                    ModelState.ErrorCount == 1 &&
                    ModelState[nameof(model.UserName)]?.Errors.Any(e =>
                        e.ErrorMessage == UserNameRules.InvalidMessage ||
                        e.ErrorMessage == "اسم المستخدم مطلوب.") == true;

                if (!onlyUserNameFormatError)
                {
                    ModelState.AddModelError(string.Empty, "يوجد تكرار في بعض البيانات المدخلة. يرجى تعديل الحقول المكررة ثم إعادة الإرسال.");
                }

                return View(model);
            }

            foreach (string error in StrongPasswordRules.Validate(model.Password ?? string.Empty, requestedUserName, requestedEmail))
            {
                ModelState.AddModelError(nameof(model.Password), error);
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            // إنشاء طلب انضمام بدلاً من حساب مباشر
            JoinRequest joinRequest = new JoinRequest
            {
                RequestType = JoinRequestType.NetworkAdministrator,
                FullName = model.FullName ?? "مدير الشبكة",
                Email = requestedEmail,
                PhoneNumber = requestedPhone,
                Notes = $"اسم المستخدم المطلوب: {requestedUserName}",
                RequestedPassword = model.Password?.Trim(),
                Status = JoinRequestStatus.Pending,
                CreatedDate = DateTime.UtcNow
            };
            joinRequest.AdminNotes = "تم حفظ كلمة المرور المطلوبة بشكل مشفر.";

            _context.JoinRequests.Add(joinRequest);
            await _context.SaveChangesAsync();

            await _requestNotificationService.NotifyJoinRequestSubmittedAsync(joinRequest);

            _logger.LogInformation($"تم إنشاء طلب انضمام لمدير شبكة جديد: {model.Email}");
            TempData["Success"] = AppMessages.OperationSuccess;
            return RedirectToAction(nameof(Login), new { app = nativeApp });
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult RegisterCollectionPoint()
        {
            string? nativeApp = BindNativeApp(null, null);
            if (nativeApp == NativeAppContext.Company)
            {
                return RedirectToAction(nameof(RegisterNetworkAdmin));
            }

            if (nativeApp is NativeAppContext.Client or NativeAppContext.Employee)
            {
                return RedirectToAction(nameof(Login), new { app = nativeApp });
            }

            return View(new CreateCollectionPointViewModel());
        }
    }
}
