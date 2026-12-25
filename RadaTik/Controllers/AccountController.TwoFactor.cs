using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RadaTik.Middleware;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Auth;
using RadaTik.ViewModels.Account;

namespace RadaTik.Controllers;

public partial class AccountController
{
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> LoginWith2fa(
        bool rememberMe,
        string? returnUrl = null,
        string? app = null,
        [FromServices] TwoFactorWhatsAppSender? whatsAppSender = null)
    {
        ApplicationUser? user = await _signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            return RedirectToAction(nameof(Login), new { app });
        }

        return View(BuildLoginWith2faModel(user, rememberMe, returnUrl, app, whatsAppSender, codeSent: false, rememberMachine: true));
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AbuseProtectionExtensions.SensitiveAuthPolicy)]
    public async Task<IActionResult> LoginWith2fa(
        LoginWith2faViewModel model,
        [FromServices] TwoFactorWhatsAppSender whatsAppSender)
    {
        ApplicationUser? user = await _signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            return RedirectToAction(nameof(Login), new { app = model.AppRole });
        }

        if (!ModelState.IsValid)
        {
            return View(BuildLoginWith2faModel(
                user, model.RememberMe, model.ReturnUrl, model.AppRole, whatsAppSender,
                model.WhatsAppCodeSent, model.RememberMachine, model.TwoFactorCode));
        }

        string code = (model.TwoFactorCode ?? string.Empty).Replace(" ", string.Empty).Replace("-", string.Empty);

        // لا نمرّر rememberClient هنا حتى لا يفشل الدخول بالكامل إذا فشلت كتابة كوكي الجهاز.
        Microsoft.AspNetCore.Identity.SignInResult result =
            await _signInManager.TwoFactorAuthenticatorSignInAsync(code, model.RememberMe, rememberClient: false);

        if (!result.Succeeded && !result.IsLockedOut)
        {
            result = await _signInManager.TwoFactorSignInAsync(
                TokenOptions.DefaultPhoneProvider,
                code,
                model.RememberMe,
                rememberClient: false);
        }

        if (result.Succeeded)
        {
            // لا نكتب كوكي التذكر في رد POST الدخول (يسبب 502 على الموبايل خلف Cloudflare).
            // نضع تذكرة قصيرة ثم نطبّق الكوكي بعد التحويل عبر TrustedDeviceCookieMiddleware.
            string? trustedDeviceTicket = null;
            if (model.RememberMachine && _signInManager is RadaTikSignInManager radatikSignIn)
            {
                trustedDeviceTicket = radatikSignIn.QueueTrustedDeviceRemember(user);
            }

            IList<string> roles = await _userManager.GetRolesAsync(user);
            string? nativeApp = BindNativeApp(model.AppRole, model.ReturnUrl);
            if (!NativeAppContext.IsRoleAllowed(nativeApp, roles))
            {
                await _signInManager.SignOutAsync();
                ModelState.AddModelError(string.Empty, NativeAppContext.DeniedMessage(nativeApp));
                return View(BuildLoginWith2faModel(
                    user, model.RememberMe, model.ReturnUrl, model.AppRole, whatsAppSender,
                    model.WhatsAppCodeSent, model.RememberMachine));
            }

            return await CompleteInteractiveLoginAsync(user, roles, nativeApp, model.ReturnUrl, trustedDeviceTicket);
        }

        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "الحساب مقفل مؤقتاً بسبب محاولات فاشلة.");
            return View(BuildLoginWith2faModel(
                user, model.RememberMe, model.ReturnUrl, model.AppRole, whatsAppSender,
                model.WhatsAppCodeSent, model.RememberMachine));
        }

        ModelState.AddModelError(string.Empty, "رمز التحقق غير صحيح.");
        return View(BuildLoginWith2faModel(
            user, model.RememberMe, model.ReturnUrl, model.AppRole, whatsAppSender,
            model.WhatsAppCodeSent, model.RememberMachine));
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AbuseProtectionExtensions.SensitiveAuthPolicy)]
    public async Task<IActionResult> SendWhatsApp2faCode(
        bool rememberMe,
        string? returnUrl = null,
        string? app = null,
        [FromServices] TwoFactorWhatsAppSender whatsAppSender = null!)
    {
        ApplicationUser? user = await _signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            return RedirectToAction(nameof(Login), new { app });
        }

        (bool ok, string message) = await whatsAppSender.SendLoginCodeAsync(user);
        TempData[ok ? "Success" : "Error"] = message;

        LoginWith2faViewModel model = BuildLoginWith2faModel(
            user, rememberMe, returnUrl, app, whatsAppSender, codeSent: ok, rememberMachine: true);
        return View("LoginWith2fa", model);
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> EnableAuthenticator(string? returnUrl = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        IList<string> roles = await _userManager.GetRolesAsync(user);
        IReadOnlyList<string> enforced = TwoFactorPolicy.ResolveEnforcedRoles(_configuration);
        bool isOptional = !TwoFactorPolicy.IsRoleEnforced(roles, enforced);
        string? safeReturnUrl = SafeTwoFactorReturnUrl(returnUrl);

        if (user.TwoFactorEnabled)
        {
            return View(new EnableAuthenticatorViewModel
            {
                IsEnabled = true,
                IsOptional = isOptional,
                CanDisable = isOptional,
                ReturnUrl = safeReturnUrl
            });
        }

        EnableAuthenticatorViewModel model = await BuildEnableAuthenticatorModelAsync(user);
        model.IsOptional = isOptional;
        model.CanDisable = isOptional;
        model.ReturnUrl = safeReturnUrl;
        return View(model);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SkipEnableAuthenticator(string? returnUrl = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        IReadOnlyList<string> enforced = TwoFactorPolicy.ResolveEnforcedRoles(_configuration);
        IList<string> roles = await _userManager.GetRolesAsync(user);
        if (TwoFactorPolicy.IsRoleEnforced(roles, enforced))
        {
            TempData["Error"] = "لا يمكن تخطي التحقق بخطوتين لهذا الحساب.";
            return RedirectToAction(nameof(EnableAuthenticator), new { returnUrl });
        }

        HttpContext.Session.Remove(TwoFactorPolicy.SessionPendingReturnUrl);
        TempData["Info"] = "يمكنك تفعيل التحقق بخطوتين لاحقاً من إعدادات الحساب.";
        return await FinishTwoFactorChangeAsync(user, roles, returnUrl);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AbuseProtectionExtensions.SensitiveAuthPolicy)]
    public async Task<IActionResult> DisableTwoFactor(string? currentPassword, string? returnUrl = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        IReadOnlyList<string> enforced = TwoFactorPolicy.ResolveEnforcedRoles(_configuration);
        IList<string> roles = await _userManager.GetRolesAsync(user);
        if (TwoFactorPolicy.IsRoleEnforced(roles, enforced))
        {
            TempData["Error"] = "لا يمكن تعطيل التحقق بخطوتين لهذا الحساب.";
            return await FinishTwoFactorChangeAsync(user, roles, returnUrl);
        }

        if (string.IsNullOrWhiteSpace(currentPassword)
            || !await _userManager.CheckPasswordAsync(user, currentPassword))
        {
            TempData["Error"] = "كلمة المرور الحالية غير صحيحة.";
            return await FinishTwoFactorChangeAsync(user, roles, returnUrl);
        }

        await _userManager.SetTwoFactorEnabledAsync(user, false);
        await _userManager.ResetAuthenticatorKeyAsync(user);
        await _signInManager.ForgetTwoFactorClientAsync();
        _logger.LogInformation("Two-factor authentication disabled for {UserName}", user.UserName);
        TempData["Success"] = "تم تعطيل التحقق بخطوتين.";
        return await FinishTwoFactorChangeAsync(user, roles, returnUrl);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AbuseProtectionExtensions.SensitiveAuthPolicy)]
    public async Task<IActionResult> EnableAuthenticator(EnableAuthenticatorViewModel model)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        IList<string> rolesForOptional = await _userManager.GetRolesAsync(user);
        IReadOnlyList<string> enforcedRoles = TwoFactorPolicy.ResolveEnforcedRoles(_configuration);
        bool isOptional = !TwoFactorPolicy.IsRoleEnforced(rolesForOptional, enforcedRoles);

        if (!ModelState.IsValid)
        {
            EnableAuthenticatorViewModel rebuilt = await BuildEnableAuthenticatorModelAsync(user);
            model.SharedKey = rebuilt.SharedKey;
            model.AuthenticatorUri = rebuilt.AuthenticatorUri;
            model.QrCodeImageBase64 = rebuilt.QrCodeImageBase64;
            model.IsOptional = isOptional;
            model.CanDisable = isOptional;
            model.ReturnUrl = SafeTwoFactorReturnUrl(model.ReturnUrl);
            return View(model);
        }

        string verificationCode = (model.Code ?? string.Empty).Replace(" ", string.Empty).Replace("-", string.Empty);
        bool isValid = await _userManager.VerifyTwoFactorTokenAsync(
            user,
            _userManager.Options.Tokens.AuthenticatorTokenProvider,
            verificationCode);

        if (!isValid)
        {
            ModelState.AddModelError(nameof(model.Code), "رمز التحقق غير صحيح. أعد المحاولة.");
            EnableAuthenticatorViewModel rebuilt = await BuildEnableAuthenticatorModelAsync(user);
            model.SharedKey = rebuilt.SharedKey;
            model.AuthenticatorUri = rebuilt.AuthenticatorUri;
            model.QrCodeImageBase64 = rebuilt.QrCodeImageBase64;
            model.IsOptional = isOptional;
            model.CanDisable = isOptional;
            model.ReturnUrl = SafeTwoFactorReturnUrl(model.ReturnUrl);
            return View(model);
        }

        await _userManager.SetTwoFactorEnabledAsync(user, true);
        _logger.LogInformation("Two-factor authentication enabled for {UserName}", user.UserName);
        TempData["Success"] = "تم تفعيل التحقق بخطوتين بنجاح.";

        string? pendingReturn = HttpContext.Session.GetString(TwoFactorPolicy.SessionPendingReturnUrl);
        HttpContext.Session.Remove(TwoFactorPolicy.SessionPendingReturnUrl);
        IList<string> roles = await _userManager.GetRolesAsync(user);
        string? destination = SafeTwoFactorReturnUrl(model.ReturnUrl) ?? pendingReturn;
        return await FinishTwoFactorChangeAsync(user, roles, destination);
    }

    private string? SafeTwoFactorReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl) || !Url.IsLocalUrl(returnUrl))
        {
            return null;
        }

        return returnUrl;
    }

    private async Task<IActionResult> FinishTwoFactorChangeAsync(
        ApplicationUser user,
        IList<string> roles,
        string? returnUrl)
    {
        string? safeReturnUrl = SafeTwoFactorReturnUrl(returnUrl);
        if (safeReturnUrl != null)
        {
            return Redirect(safeReturnUrl);
        }

        return await CompleteInteractiveLoginAsync(user, roles, NativeAppContext.Detect(Request), null);
    }

    private LoginWith2faViewModel BuildLoginWith2faModel(
        ApplicationUser user,
        bool rememberMe,
        string? returnUrl,
        string? app,
        TwoFactorWhatsAppSender? whatsAppSender,
        bool codeSent,
        bool rememberMachine = true,
        string? twoFactorCode = null)
    {
        bool canWhatsApp = whatsAppSender?.IsConfiguredForUser(user) == true;
        return new LoginWith2faViewModel
        {
            TwoFactorCode = twoFactorCode ?? string.Empty,
            RememberMe = rememberMe,
            RememberMachine = rememberMachine,
            ReturnUrl = returnUrl,
            AppRole = BindNativeApp(app, returnUrl),
            CanSendWhatsApp = canWhatsApp,
            WhatsAppMaskedPhone = canWhatsApp ? whatsAppSender!.MaskedPhone(user) : null,
            WhatsAppCodeSent = codeSent
        };
    }

    private Task<IActionResult> CompleteInteractiveLoginAsync(
        ApplicationUser user,
        IList<string> roles,
        string? nativeApp,
        string? returnUrl,
        string? trustedDeviceTicket = null)
    {
        HttpContext.Session.Remove(AreaIsolationMiddleware.SessionKeyActiveArea);

        string? activeArea = null;
        IActionResult redirect;

        if (roles.Contains(RoleNames.SystemAdministrator) || roles.Contains(RoleNames.SystemEmployee))
        {
            activeArea = "SystemAdmin";
            redirect = user.MustChangePassword
                ? Redirect("/systemAdmin/setup/requiredPassword")
                : RedirectToAction("Index", "SystemAdmin", new { area = "SystemAdmin", tab = "dashboard" });
        }
        else if (roles.Contains(RoleNames.CollectionPoint))
        {
            activeArea = "CollectionPoint";
            redirect = Redirect("/collectionPoint/dashboard");
        }
        else if (roles.Contains(RoleNames.Client))
        {
            activeArea = "ClientPortal";
            redirect = user.MustChangePassword
                ? Redirect("/clientPortal/setup/requiredPassword")
                : Redirect("/clientPortal/dashboard");
        }
        else if (roles.Contains(RoleNames.CompanyEmployee) || roles.Contains(RoleNames.EmployeeLegacy))
        {
            activeArea = "CompanyEmployee";
            redirect = RedirectToRoute("employee-dashboard");
        }
        else if (roles.Contains(RoleNames.NetworkAdministrator))
        {
            activeArea = "CompanyAdmin";
            redirect = user.MustChangePassword
                ? Redirect("/networkManager/setup/requiredPassword")
                : RedirectToRoute("networkManager-dashboard");
        }
        else if (roles.Contains(RoleNames.RegulatoryViewer))
        {
            activeArea = "RegulatoryPortal";
            redirect = RedirectToRoute("regulatory-dashboard");
        }
        else
        {
            redirect = RedirectToLocal(returnUrl);
        }

        if (!string.IsNullOrWhiteSpace(activeArea))
        {
            HttpContext.Session.SetString(AreaIsolationMiddleware.SessionKeyActiveArea, activeArea);
        }

        return Task.FromResult(AttachTrustedDeviceTicket(redirect, trustedDeviceTicket));
    }

    private IActionResult AttachTrustedDeviceTicket(IActionResult result, string? ticket)
    {
        if (string.IsNullOrWhiteSpace(ticket))
        {
            return result;
        }

        string? url = result switch
        {
            RedirectResult rr => rr.Url,
            RedirectToActionResult ra => Url.Action(ra.ActionName, ra.ControllerName, ra.RouteValues),
            RedirectToRouteResult rt => Url.RouteUrl(rt.RouteName, rt.RouteValues),
            _ => null
        };

        if (string.IsNullOrWhiteSpace(url))
        {
            return result;
        }

        return Redirect(TwoFactorDeviceRememberCookie.AppendTicketToUrl(url, ticket));
    }

    private async Task<EnableAuthenticatorViewModel> BuildEnableAuthenticatorModelAsync(ApplicationUser user)
    {
        string? unformattedKey = await _userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(unformattedKey))
        {
            await _userManager.ResetAuthenticatorKeyAsync(user);
            unformattedKey = await _userManager.GetAuthenticatorKeyAsync(user) ?? string.Empty;
        }

        string email = user.Email ?? user.UserName ?? "user";
        string uri = AuthenticatorQr.BuildOtpAuthUri(email, unformattedKey);
        return new EnableAuthenticatorViewModel
        {
            SharedKey = AuthenticatorQr.FormatKey(unformattedKey),
            AuthenticatorUri = uri,
            QrCodeImageBase64 = AuthenticatorQr.ToPngDataUri(uri)
        };
    }
}
