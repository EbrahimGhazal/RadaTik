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

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(AbuseProtectionExtensions.PublicFormPolicy)]
        public async Task<IActionResult> RegisterCollectionPoint(CreateCollectionPointViewModel model)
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
            model.FullName = (model.FullName ?? string.Empty).Trim();
            model.Address = (model.Address ?? string.Empty).Trim();
            model.MapLocation = (model.MapLocation ?? string.Empty).Trim();

            if (!string.IsNullOrWhiteSpace(requestedUserName))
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

            List<JoinRequest> pendingOrReviewRequests = await _context.JoinRequests
                .Where(r =>
                    r.RequestType == JoinRequestType.CollectionPoint &&
                    r.Status != JoinRequestStatus.Rejected)
                .ToListAsync();

            if (pendingOrReviewRequests.Any(r => string.Equals((r.Email ?? string.Empty).Trim(), requestedEmail, StringComparison.OrdinalIgnoreCase)))
            {
                ModelState.AddModelError(nameof(model.Email), "يوجد طلب سابق لنقطة تحصيل بنفس البريد الإلكتروني.");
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
                    ModelState.AddModelError(nameof(model.PhoneNumber), "يوجد طلب سابق لنقطة تحصيل بنفس رقم الجوال.");
                }
            }

            if (!string.IsNullOrWhiteSpace(requestedUserName))
            {
                bool hasDuplicateUserNameRequest = pendingOrReviewRequests.Any(r =>
                    string.Equals(ExtractValue(r.Notes, "اسم المستخدم المطلوب:"), requestedUserName, StringComparison.OrdinalIgnoreCase));

                if (hasDuplicateUserNameRequest)
                {
                    ModelState.AddModelError(nameof(model.UserName), "يوجد طلب سابق لنقطة تحصيل بنفس اسم المستخدم.");
                }
            }

            if (!ModelState.IsValid)
            {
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

            string notes =
                $"اسم المستخدم المطلوب: {requestedUserName}\n" +
                $"الموقع على الخريطة: {model.MapLocation}\n" +
                $"الرصيد الابتدائي المطلوب: {model.InitialBalance}";

            JoinRequest request = new JoinRequest
            {
                RequestType = JoinRequestType.CollectionPoint,
                FullName = model.FullName,
                Email = requestedEmail,
                PhoneNumber = requestedPhone,
                Address = model.Address,
                Notes = notes,
                RequestedPassword = model.Password?.Trim(),
                Status = JoinRequestStatus.Pending,
                CreatedDate = DateTime.UtcNow
            };

            _context.JoinRequests.Add(request);
            await _context.SaveChangesAsync();

            await _requestNotificationService.NotifyJoinRequestSubmittedAsync(request);

            TempData["Success"] = AppMessages.OperationSuccess;
            return RedirectToAction(nameof(Login), new { app = nativeApp });
        }
    }
}
