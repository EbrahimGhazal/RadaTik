using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Middleware;
using RadaTik.Services;
using RadaTik.Services.Auth;
using RadaTik.ViewModels.Account;

namespace RadaTik.Controllers
{
    public partial class AccountController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<AccountController> _logger;
        private readonly IConfiguration _configuration;
        private readonly IRequestNotificationService _requestNotificationService;
        private readonly ILoginIdentityResolver _loginIdentityResolver;
        private readonly IPasswordResetIdentityResolver _passwordResetIdentityResolver;
        private readonly IPasswordResetGuard _passwordResetGuard;
        private readonly IPasswordResetRoutingPolicy _passwordResetRoutingPolicy;
        private readonly IHostEnvironment _hostEnvironment;

        private const string GenericPasswordResetInfo =
            "إذا وُجد حساب مطابق ومؤهّل، ستصلك تعليمات استعادة كلمة المرور أو سيُراجع طلبك.";

        public AccountController(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            ApplicationDbContext context,
            ILogger<AccountController> logger,
            IConfiguration configuration,
            IRequestNotificationService requestNotificationService,
            ILoginIdentityResolver loginIdentityResolver,
            IPasswordResetIdentityResolver passwordResetIdentityResolver,
            IPasswordResetGuard passwordResetGuard,
            IPasswordResetRoutingPolicy passwordResetRoutingPolicy,
            IHostEnvironment hostEnvironment)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _context = context;
            _logger = logger;
            _configuration = configuration;
            _requestNotificationService = requestNotificationService;
            _loginIdentityResolver = loginIdentityResolver;
            _passwordResetIdentityResolver = passwordResetIdentityResolver;
            _passwordResetGuard = passwordResetGuard;
            _passwordResetRoutingPolicy = passwordResetRoutingPolicy;
            _hostEnvironment = hostEnvironment;
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult AppUpdateRequired(string? app = null)
        {
            string? nativeApp = BindNativeApp(app, null);
            ViewData["Title"] = "تحديث التطبيق";
            ViewData["NativeAppDownload"] = NativeAppContext.DownloadPath(nativeApp);
            return View();
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult Login(string? returnUrl = null, string? app = null, int? frozenCompany = null, int? clearApp = null)
        {
            // Browser QA / switching roles: allow clearing the sticky native-app cookie.
            bool clearNative = clearApp == 1
                || string.Equals(app, "web", StringComparison.OrdinalIgnoreCase)
                || string.Equals(app, "none", StringComparison.OrdinalIgnoreCase);
            if (clearNative)
            {
                CookieOptions clearOpts = NativeAppContext.CreateCookieOptions(Request);
                clearOpts.Expires = DateTimeOffset.UnixEpoch;
                Response.Cookies.Append(NativeAppContext.CookieName, string.Empty, clearOpts);
                Response.Cookies.Delete(NativeAppContext.CookieName, clearOpts);
                app = null;
                ViewData["ReturnUrl"] = returnUrl;
                ViewData["NativeApp"] = null;
                ViewData["NativeAppName"] = null;
                if (frozenCompany == 1)
                {
                    TempData["Error"] = CompanyFreezeGuardMiddleware.FrozenCompanyMessage;
                }

                return View(new LoginViewModel { AppRole = null });
            }

            ViewData["ReturnUrl"] = returnUrl;
            BindNativeApp(app, returnUrl);
            if (frozenCompany == 1)
            {
                TempData["Error"] = CompanyFreezeGuardMiddleware.FrozenCompanyMessage;
            }

            return View(new LoginViewModel { AppRole = ViewData["NativeApp"] as string });
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(AbuseProtectionExtensions.SensitiveAuthPolicy)]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            string? nativeApp = BindNativeApp(model.AppRole, returnUrl);
            model.AppRole = nativeApp;

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            LoginResolveResult resolve = await _loginIdentityResolver.ResolveDetailedAsync(model.UserName);
            if (resolve.IsAmbiguous)
            {
                return View("SelectLoginSubscription", new SelectLoginSubscriptionViewModel
                {
                    UserName = model.UserName ?? string.Empty,
                    Password = model.Password ?? string.Empty,
                    RememberMe = model.RememberMe,
                    ReturnUrl = returnUrl,
                    AppRole = nativeApp,
                    Candidates = resolve.Candidates.ToList()
                });
            }

            ApplicationUser? user = resolve.User;

            if (user == null)
            {
                JoinRequest? pendingOrRejectedRequest = await _context.JoinRequests
                    .Where(r => r.RequestType == JoinRequestType.NetworkAdministrator)
                    .OrderByDescending(r => r.CreatedDate)
                    .FirstOrDefaultAsync(r =>
                        r.Email == model.UserName ||
                        (r.Notes != null && r.Notes.Contains(model.UserName)));

                if (pendingOrRejectedRequest != null)
                {
                    if (pendingOrRejectedRequest.Status == JoinRequestStatus.Pending ||
                        pendingOrRejectedRequest.Status == JoinRequestStatus.UnderReview)
                    {
                        ModelState.AddModelError(string.Empty, "طلب إنشاء حساب مدير الشركة قيد الانتظار. يرجى الانتظار حتى تتم الموافقة.");
                        return View(model);
                    }

                    if (pendingOrRejectedRequest.Status == JoinRequestStatus.Rejected)
                    {
                        string reason = string.IsNullOrWhiteSpace(pendingOrRejectedRequest.AdminNotes)
                            ? "لم يتم تحديد السبب."
                            : pendingOrRejectedRequest.AdminNotes;
                        ModelState.AddModelError(string.Empty, $"تم رفض طلب إنشاء حساب مدير الشركة. السبب: {reason}");
                        return View(model);
                    }
                }

                ModelState.AddModelError(string.Empty, "اسم المستخدم أو كلمة المرور غير صحيحة");
                return View(model);
            }

            if (!user.IsActive && !user.ClientId.HasValue)
            {
                ModelState.AddModelError(string.Empty, "تم تجميد حسابك من قبل إدارة النظام. يرجى التواصل مع الدعم.");
                return View(model);
            }

            if (await _userManager.IsLockedOutAsync(user))
            {
                ModelState.AddModelError(
                    string.Empty,
                    "الحساب مقفل مؤقتاً بسبب محاولات دخول فاشلة. حاول مرة أخرى لاحقاً.");
                return View(model);
            }

            bool persistSession = model.RememberMe || nativeApp != null;
            Microsoft.AspNetCore.Identity.SignInResult result = await _signInManager.PasswordSignInAsync(
                user.UserName!,
                model.Password,
                persistSession,
                lockoutOnFailure: true);

            if (result.RequiresTwoFactor)
            {
                return RedirectToAction(nameof(LoginWith2fa), new
                {
                    returnUrl,
                    rememberMe = persistSession,
                    app = nativeApp
                });
            }

            if (result.Succeeded)
            {
                _logger.LogInformation("المستخدم {UserName} سجل دخول بنجاح", user.UserName);
                IList<string> roles = await _userManager.GetRolesAsync(user);
                if (!NativeAppContext.IsRoleAllowed(nativeApp, roles))
                {
                    await _signInManager.SignOutAsync();
                    HttpContext.Session.Remove(AreaIsolationMiddleware.SessionKeyActiveArea);
                    ModelState.AddModelError(string.Empty, NativeAppContext.DeniedMessage(nativeApp));
                    return View(model);
                }

                // 2FA اختياري: يُطلب رمز التحقق فقط إن كان مفعّلاً مسبقاً على الحساب (RequiresTwoFactor أعلاه).
                await RequireStrongerClientPortalPasswordAsync(user, model.Password);
                return await CompleteInteractiveLoginAsync(user, roles, nativeApp, returnUrl);
            }

            if (result.IsLockedOut)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "الحساب مقفل مؤقتاً بسبب محاولات دخول فاشلة. حاول مرة أخرى لاحقاً.");
                return View(model);
            }

            ModelState.AddModelError(string.Empty, "اسم المستخدم أو كلمة المرور غير صحيحة");
            return View(model);
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(AbuseProtectionExtensions.SensitiveAuthPolicy)]
        public async Task<IActionResult> SelectLoginSubscription(SelectLoginSubscriptionViewModel model)
        {
            string? nativeApp = BindNativeApp(model.AppRole, model.ReturnUrl);
            model.AppRole = nativeApp;

            LoginResolveResult resolve = await _loginIdentityResolver.ResolveDetailedAsync(model.UserName);
            model.Candidates = resolve.Candidates.ToList();
            if (!resolve.IsAmbiguous || model.Candidates.Count == 0)
            {
                return RedirectToAction(nameof(Login), new { app = nativeApp, returnUrl = model.ReturnUrl });
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            LoginSubscriptionCandidate? chosen = model.Candidates
                .FirstOrDefault(c => c.ClientId == model.SelectedClientId);
            if (chosen == null || string.IsNullOrWhiteSpace(chosen.ApplicationUserId))
            {
                ModelState.AddModelError(string.Empty, "الاشتراك المحدد غير صالح.");
                return View(model);
            }

            ApplicationUser? user = await _userManager.FindByIdAsync(chosen.ApplicationUserId);
            if (user == null || user.ClientId != model.SelectedClientId)
            {
                ModelState.AddModelError(string.Empty, "تعذر العثور على حساب الاشتراك المحدد.");
                return View(model);
            }

            if (!user.IsActive && !user.ClientId.HasValue)
            {
                ModelState.AddModelError(string.Empty, "تم تجميد حسابك من قبل إدارة النظام. يرجى التواصل مع الدعم.");
                return View(model);
            }

            bool persistSession = model.RememberMe || nativeApp != null;
            Microsoft.AspNetCore.Identity.SignInResult result = await _signInManager.PasswordSignInAsync(
                user.UserName!,
                model.Password,
                persistSession,
                lockoutOnFailure: true);

            if (result.RequiresTwoFactor)
            {
                return RedirectToAction(nameof(LoginWith2fa), new
                {
                    returnUrl = model.ReturnUrl,
                    rememberMe = persistSession,
                    app = nativeApp
                });
            }

            if (result.Succeeded)
            {
                IList<string> roles = await _userManager.GetRolesAsync(user);
                if (!NativeAppContext.IsRoleAllowed(nativeApp, roles))
                {
                    await _signInManager.SignOutAsync();
                    HttpContext.Session.Remove(AreaIsolationMiddleware.SessionKeyActiveArea);
                    ModelState.AddModelError(string.Empty, NativeAppContext.DeniedMessage(nativeApp));
                    return View(model);
                }

                await RequireStrongerClientPortalPasswordAsync(user, model.Password);
                return await CompleteInteractiveLoginAsync(user, roles, nativeApp, model.ReturnUrl);
            }

            if (result.IsLockedOut)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "الحساب مقفل مؤقتاً بسبب محاولات دخول فاشلة. حاول مرة أخرى لاحقاً.");
                return View(model);
            }

            ModelState.AddModelError(string.Empty, "اسم المستخدم أو كلمة المرور غير صحيحة");
            return View(model);
        }

        private async Task RequireStrongerClientPortalPasswordAsync(ApplicationUser user, string? password)
        {
            if (user.ClientId is null || string.IsNullOrEmpty(password) || password.Length >= ClientPasswordRules.MinimumLength)
            {
                return;
            }

            if (!user.MustChangePassword)
            {
                user.MustChangePassword = true;
                await _userManager.UpdateAsync(user);
            }
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            HttpContext.Session.Remove(AreaIsolationMiddleware.SessionKeyActiveArea);
            // Web role-switching: drop native-app cookie so the next login is not stuck on the previous app.
            Response.Cookies.Delete(NativeAppContext.CookieName);
            _logger.LogInformation("تم تسجيل الخروج");
            return RedirectToAction(nameof(Login));
        }

        /// <summary>
        /// GET logout helper for local QA only. Disabled in production to avoid logout CSRF via image/link GET.
        /// </summary>
        [HttpGet]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> LogoutGet([FromServices] IWebHostEnvironment environment)
        {
            if (!environment.IsDevelopment())
            {
                return NotFound();
            }

            await _signInManager.SignOutAsync();
            HttpContext.Session.Remove(AreaIsolationMiddleware.SessionKeyActiveArea);
            Response.Cookies.Delete(NativeAppContext.CookieName);
            return RedirectToAction(nameof(Login));
        }
    }
}
