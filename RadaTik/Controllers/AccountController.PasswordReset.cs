using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Auth;
using RadaTik.ViewModels.Account;

namespace RadaTik.Controllers
{
    public partial class AccountController
    {
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            return View();
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        /// <summary>
        /// طلب استعادة يدوي فقط: التعرف عبر اسم مستخدم / بريد / جوال، ثم توجيه تلقائي
        /// لمدير الشركة أو مدير النظام حسب دور الحساب (مسار البريد مخفي حالياً).
        /// </summary>
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            // البريد مخفي من الواجهة حالياً — أي طلب يُعالَج كطلب إداري موجَّه تلقائياً.
            model.ResetMethod = PasswordResetMethod.AdminRequest;

            string lookup = (model.AccountLookup ?? string.Empty).Trim();
            string? clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

            if (!_passwordResetGuard.TryConsumeRequestQuota("ip:" + clientIp, out TimeSpan ipRetry))
            {
                ModelState.AddModelError("",
                    $"تجاوزت الحد المسموح من المحاولات. حاول بعد {(int)Math.Ceiling(ipRetry.TotalMinutes)} دقيقة.");
                return View(model);
            }

            ApplicationUser? user = await _passwordResetIdentityResolver.ResolveAsync(lookup);
            if (user == null)
            {
                TempData["Info"] = GenericPasswordResetInfo;
                return View("ForgotPasswordConfirmation");
            }

            if (!_passwordResetGuard.TryConsumeRequestQuota("user:" + user.Id, out TimeSpan userRetry))
            {
                ModelState.AddModelError("",
                    $"تجاوزت الحد المسموح من المحاولات لهذا الحساب. حاول بعد {(int)Math.Ceiling(userRetry.TotalMinutes)} دقيقة.");
                return View(model);
            }

            IList<string> roles = await _userManager.GetRolesAsync(user);
            PasswordResetEligibility eligibility = _passwordResetRoutingPolicy.Evaluate(roles);
            if (!eligibility.CanRequest)
            {
                TempData["Info"] = GenericPasswordResetInfo;
                return View("ForgotPasswordConfirmation");
            }

            string accountEmail = (user.Email ?? string.Empty).Trim();
            return await StartAdminResetAsync(user, accountEmail, lookup, model.Notes, eligibility);
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult VerifyResetCode()
        {
            if (TempData["ResetRequestId"] == null)
            {
                return RedirectToAction(nameof(ForgotPassword));
            }

            TempData.Keep("ResetRequestId");
            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyResetCode(VerifyCodeViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            int? requestId = TempData["ResetRequestId"] as int?;
            if (requestId == null)
            {
                return RedirectToAction(nameof(ForgotPassword));
            }

            PasswordResetRequest? resetRequest = await _context.PasswordResetRequests
                .Include(r => r.User)
                .FirstOrDefaultAsync(r => r.Id == requestId);

            if (resetRequest == null)
            {
                ModelState.AddModelError("", AppMessages.InvalidRequest);
                return View(model);
            }

            if (resetRequest.Status is PasswordResetStatus.Cancelled or PasswordResetStatus.Expired)
            {
                ModelState.AddModelError("", "انتهت صلاحية هذا الطلب. اطلب رمزاً جديداً.");
                return View(model);
            }

            if (resetRequest.CodeExpiryDate < DateTime.UtcNow)
            {
                resetRequest.Status = PasswordResetStatus.Expired;
                await _context.SaveChangesAsync();
                ModelState.AddModelError("", "انتهت صلاحية رمز التحقق. يرجى طلب رمز جديد.");
                return View(model);
            }

            if (!PasswordResetCodeHasher.Matches(resetRequest.VerificationCode, model.Code))
            {
                _passwordResetGuard.RegisterFailedCodeAttempt(resetRequest.Id, out bool lockedOut);
                if (lockedOut)
                {
                    resetRequest.Status = PasswordResetStatus.Cancelled;
                    resetRequest.Notes = "أُلغي بعد محاولات رمز خاطئة متكررة.";
                    await _context.SaveChangesAsync();
                    ModelState.AddModelError("", "تم إيقاف المحاولات لهذا الرمز. اطلب رمزاً جديداً.");
                    return View(model);
                }

                ModelState.AddModelError("", "رمز التحقق غير صحيح");
                TempData["ResetRequestId"] = requestId;
                return View(model);
            }

            _passwordResetGuard.ClearFailedCodeAttempts(resetRequest.Id);
            resetRequest.Status = PasswordResetStatus.Verified;
            await _context.SaveChangesAsync();

            TempData["ResetRequestId"] = requestId;
            return RedirectToAction(nameof(ResetPassword));
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ResetPassword()
        {
            if (TempData["ResetRequestId"] == null)
            {
                return RedirectToAction(nameof(ForgotPassword));
            }

            TempData.Keep("ResetRequestId");
            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            int? requestId = TempData["ResetRequestId"] as int?;
            if (requestId == null)
            {
                return RedirectToAction(nameof(ForgotPassword));
            }

            PasswordResetRequest? resetRequest = await _context.PasswordResetRequests
                .Include(r => r.User)
                .FirstOrDefaultAsync(r => r.Id == requestId && r.Status == PasswordResetStatus.Verified);

            if (resetRequest == null || resetRequest.User == null)
            {
                ModelState.AddModelError("", AppMessages.InvalidRequest);
                return View(model);
            }

            IReadOnlyList<string> passwordErrors = AccountPasswordPolicy.Validate(resetRequest.User, model.NewPassword);
            if (passwordErrors.Count > 0)
            {
                ModelState.AddModelError(nameof(model.NewPassword), passwordErrors[0]);
                return View(model);
            }

            string token = await _userManager.GeneratePasswordResetTokenAsync(resetRequest.User);
            IdentityResult result = await _userManager.ResetPasswordAsync(resetRequest.User, token, model.NewPassword);

            if (result.Succeeded)
            {
                resetRequest.Status = PasswordResetStatus.Completed;
                resetRequest.ProcessedDate = DateTime.UtcNow;
                resetRequest.VerificationCode = null;

                List<PasswordResetRequest> openRequests = await _context.PasswordResetRequests
                    .Where(r => r.UserId == resetRequest.UserId
                                && r.Id != resetRequest.Id
                                && (r.Status == PasswordResetStatus.CodeSent
                                    || r.Status == PasswordResetStatus.Verified
                                    || r.Status == PasswordResetStatus.Pending))
                    .ToListAsync();
                foreach (PasswordResetRequest open in openRequests)
                {
                    open.Status = PasswordResetStatus.Cancelled;
                    open.VerificationCode = null;
                    open.ProcessedDate = DateTime.UtcNow;
                }

                await _context.SaveChangesAsync();
                _passwordResetGuard.ClearFailedCodeAttempts(resetRequest.Id);

                _logger.LogInformation("Password reset completed for user {UserId}", resetRequest.UserId);
                TempData["Success"] = AppMessages.OperationSuccess;
                return RedirectToAction(nameof(Login));
            }

            foreach (IdentityError error in result.Errors)
            {
                ModelState.AddModelError("", error.Description);
            }

            TempData["ResetRequestId"] = requestId;
            return View(model);
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ForgotPasswordConfirmation()
        {
            return View();
        }

        private async Task<IActionResult> StartEmailResetAsync(ApplicationUser user, string accountEmail)
        {
            if (string.IsNullOrWhiteSpace(accountEmail))
            {
                TempData["Info"] = GenericPasswordResetInfo;
                return View("ForgotPasswordConfirmation");
            }

            string verificationCode = _passwordResetGuard.GenerateNumericCode();
            PasswordResetRequest resetRequest = new PasswordResetRequest
            {
                UserId = user.Id,
                Email = accountEmail,
                ResetMethod = PasswordResetMethod.Email,
                VerificationCode = PasswordResetCodeHasher.Hash(verificationCode),
                CodeExpiryDate = DateTime.UtcNow.Add(_passwordResetGuard.CodeLifetime),
                Status = PasswordResetStatus.CodeSent,
                CreatedDate = DateTime.UtcNow
            };

            _context.PasswordResetRequests.Add(resetRequest);
            await _context.SaveChangesAsync();

            bool sent = await SendPasswordResetCodeEmailAsync(accountEmail, verificationCode);
            if (!sent)
            {
                _logger.LogWarning("Password reset email failed for user {UserId}", user.Id);

                if (_hostEnvironment.IsDevelopment())
                {
                    _logger.LogInformation("DEV password reset code for {Email}: {Code}", accountEmail, verificationCode);
                    TempData["ResetRequestId"] = resetRequest.Id;
                    TempData["Info"] = $"تعذر إرسال البريد (تطوير). رمز التحقق: {verificationCode}";
                    return RedirectToAction(nameof(VerifyResetCode));
                }

                resetRequest.Status = PasswordResetStatus.Cancelled;
                resetRequest.Notes = "تعذر إرسال البريد الإلكتروني.";
                await _context.SaveChangesAsync();
                TempData["Info"] =
                    "تعذر إرسال البريد حالياً. جرّب لاحقاً أو اختر «طلب لمدير الشركة».";
                return View("ForgotPasswordConfirmation");
            }

            TempData["ResetRequestId"] = resetRequest.Id;
            TempData["Info"] = "إن وُجد بريد مسجّل، أرسلنا رمز التحقق إليه. أدخله أدناه.";
            return RedirectToAction(nameof(VerifyResetCode));
        }

        private async Task<IActionResult> StartAdminResetAsync(
            ApplicationUser user,
            string accountEmail,
            string lookup,
            string? notes,
            PasswordResetEligibility eligibility)
        {
            bool escalateToSystemAdmin = eligibility.AdminAudience == PasswordResetAudience.SystemAdmin;
            string routeNote = escalateToSystemAdmin ? "Target:SystemAdmin" : "Target:CompanyAdmin";
            string? userNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
            string combinedNotes = string.IsNullOrWhiteSpace(userNotes)
                ? routeNote
                : $"{routeNote} | {userNotes}";

            PasswordResetRequest adminRequest = new PasswordResetRequest
            {
                UserId = user.Id,
                Email = string.IsNullOrWhiteSpace(accountEmail) ? lookup : accountEmail,
                ResetMethod = PasswordResetMethod.AdminRequest,
                TargetAudience = (int)eligibility.AdminAudience,
                Status = PasswordResetStatus.Pending,
                Notes = combinedNotes,
                CreatedDate = DateTime.UtcNow
            };

            _context.PasswordResetRequests.Add(adminRequest);
            await _context.SaveChangesAsync();

            try
            {
                await _requestNotificationService.NotifyPasswordResetRequestedAsync(
                    adminRequest,
                    user.FullName ?? user.UserName,
                    escalateToSystemAdmin);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to notify admins about password reset request {RequestId}", adminRequest.Id);
            }

            _logger.LogInformation(
                "Password reset admin request {RequestId} from user {UserId} audience={Audience}",
                adminRequest.Id,
                user.Id,
                eligibility.AdminAudience);

            TempData["Success"] = AppMessages.OperationSuccess;
            TempData["Info"] = eligibility.AdminConfirmationMessage;
            return View("ForgotPasswordConfirmation");
        }
    }
}
