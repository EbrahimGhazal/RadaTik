using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Areas.CompanyAdmin.ViewModels;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Security;
using RadaTik.Services.CompanySettings;
using RadaTik.ViewModels.Admin;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
public partial class CompanySettingsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly CompanySettingsService _settings;

    public CompanySettingsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        CompanySettingsService settings)
    {
        _context = context;
        _userManager = userManager;
        _settings = settings;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        if (!await _settings.IsSetupCompletedAsync(scope.CompanyNetworkId, ct))
        {
            return RedirectToAction(nameof(Setup));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        ViewData["Title"] = "إعدادات الشركة";
        ViewBag.HubActiveSection = "overview";
        return View(await BuildHubAsync(scope, user.Id, ct));
    }

    [HttpGet]
    public async Task<IActionResult> Policy(CancellationToken ct)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        if (!await _settings.IsSetupCompletedAsync(scope.CompanyNetworkId, ct))
        {
            return RedirectToAction(nameof(Setup));
        }

        ViewData["Title"] = "الملكية والشركاء والزكاة";
        ViewBag.HubActiveSection = "policy";
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        CompanySettingsFormViewModel model = await BuildFormAsync(scope, isInitialSetup: false, user, ct);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Policy(CompanySettingsFormViewModel model, CancellationToken ct)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        if (!await _settings.IsSetupCompletedAsync(scope.CompanyNetworkId, ct))
        {
            return RedirectToAction(nameof(Setup));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        ViewData["Title"] = "الملكية والشركاء والزكاة";
        model.IsInitialSetup = false;
        model.SetupCompleted = true;
        model.CompanyName = scope.CompanyNetworkName;

        CompanySettingsPayload? payload = await BuildPayloadAsync(scope.CompanyNetworkId, user, model, ct);
        if (payload == null)
        {
            model.EligibleAdmins = await LoadEligibleAdminsAsync(scope.CompanyNetworkId, ct);
            return View(model);
        }

        CompanySettingsSubmitResult result = await _settings.SubmitAsync(
            scope.CompanyNetworkId, user.Id, payload, isInitialSetup: false, ct);

        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message);
            model.EligibleAdmins = await LoadEligibleAdminsAsync(scope.CompanyNetworkId, ct);
            return View(model);
        }

        TempData["Success"] = result.Message;
        return result.AppliedImmediately
            ? RedirectToAction(nameof(Policy))
            : RedirectToAction(nameof(ChangeRequests));
    }

    [HttpGet]
    public async Task<IActionResult> Setup(CancellationToken ct)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        if (await _settings.IsSetupCompletedAsync(scope.CompanyNetworkId, ct))
        {
            return RedirectToAction(nameof(Index));
        }

        ViewData["Title"] = "تهيئة إعدادات الشركة";
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        CompanySettingsFormViewModel model = await BuildFormAsync(scope, isInitialSetup: true, user, ct);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Setup(CompanySettingsFormViewModel model, CancellationToken ct)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        if (await _settings.IsSetupCompletedAsync(scope.CompanyNetworkId, ct))
        {
            return RedirectToAction(nameof(Index));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        ViewData["Title"] = "تهيئة إعدادات الشركة";
        model.IsInitialSetup = true;
        model.CompanyName = scope.CompanyNetworkName;

        CompanySettingsPayload? payload = await BuildPayloadAsync(scope.CompanyNetworkId, user, model, ct);
        if (payload == null)
        {
            model.EligibleAdmins = await LoadEligibleAdminsAsync(scope.CompanyNetworkId, ct);
            ViewData["SetupRevealAll"] = true;
            return View(model);
        }

        CompanySettingsSubmitResult result = await _settings.SubmitAsync(
            scope.CompanyNetworkId, user.Id, payload, isInitialSetup: true, ct);

        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message);
            model.EligibleAdmins = await LoadEligibleAdminsAsync(scope.CompanyNetworkId, ct);
            ViewData["SetupRevealAll"] = true;
            return View(model);
        }

        TempData["Success"] = result.Message;
        if (result.SetupCompleted || result.AppliedImmediately)
        {
            return RedirectToAction(nameof(Index));
        }

        return RedirectToAction(nameof(ChangeRequests));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePartnerAccount(
        CreateCompanyPartnerAccountRequest request,
        CancellationToken ct)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return PartnerJson(false, "تعذر تحديد الشركة الحالية.");
        }

        ApplicationUser? actor = await _userManager.GetUserAsync(User);
        if (actor == null)
        {
            return Challenge();
        }

        CreateEmployeeViewModel account = new()
        {
            UserName = (request.UserName ?? string.Empty).Trim(),
            Email = (request.Email ?? string.Empty).Trim(),
            FullName = (request.FullName ?? string.Empty).Trim(),
            PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
            Password = request.Password ?? string.Empty,
            ConfirmPassword = request.ConfirmPassword ?? string.Empty,
            IsActive = true
        };

        List<string> errors = [];
        if (string.IsNullOrWhiteSpace(account.FullName))
        {
            errors.Add("الاسم الكامل مطلوب.");
        }

        string? userNameError = UserNameRules.ValidateOrError(account.UserName);
        if (userNameError != null)
        {
            errors.Add(userNameError);
        }

        CreateEmployeeAccountValidationResult validation = await CreateEmployeeAccountValidator.ValidateAsync(
            _userManager, account, ct);
        if (!validation.IsValid)
        {
            errors.AddRange(validation.GeneralErrors);
            errors.AddRange(validation.FieldErrors.SelectMany(pair => pair.Value));
        }

        errors.AddRange(StrongPasswordRules.Validate(account.Password, account.UserName, account.Email));
        errors = errors
            .Where(error => !string.IsNullOrWhiteSpace(error))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (errors.Count > 0)
        {
            return PartnerJson(false, string.Join(" ", errors));
        }

        int adminCount = (await _userManager.GetUsersInRoleAsync(RoleNames.NetworkAdministrator))
            .Count(u => u.IsActive && u.NetworkId == scope.CompanyNetworkId);
        if (adminCount >= 12)
        {
            return PartnerJson(false, "بلغت الحد الأقصى لمديري الشركة على هذه الشبكة (12).");
        }

        ApplicationUser partner = new()
        {
            UserName = account.UserName,
            Email = account.Email,
            FullName = account.FullName,
            PhoneNumber = account.PhoneNumber ?? string.Empty,
            NetworkId = scope.CompanyNetworkId,
            CreatedDate = DateTime.UtcNow,
            IsActive = true,
            EmailConfirmed = true
        };

        IdentityResult created = await JoinRequestPasswordHelper.CreateUserAsync(
            _userManager, partner, account.Password);
        if (!created.Succeeded)
        {
            return PartnerJson(false, string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        JoinRequestPasswordHelper.ApplyPostProvisionPasswordPolicy(
            partner, account.Password, generatedTemporaryPassword: false);
        await _userManager.UpdateAsync(partner);

        IdentityResult roleResult = await _userManager.AddToRoleAsync(partner, RoleNames.NetworkAdministrator);
        if (!roleResult.Succeeded)
        {
            await _userManager.DeleteAsync(partner);
            return PartnerJson(false, "تعذر منح صلاحية مدير الشركة للحساب الجديد.");
        }

        return PartnerJson(
            true,
            "تم إنشاء حساب الشريك.",
            new
            {
                userId = partner.Id,
                userName = partner.UserName,
                displayName = partner.FullName,
                displayLabel = $"{partner.FullName} ({partner.UserName})"
            });
    }

    [HttpGet]
    public async Task<IActionResult> ChangeRequests(CancellationToken ct)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        ViewData["Title"] = "موافقات إعدادات الشركة";
        List<CompanySettingsChangeRequest> rows = await _settings.ListRequestsAsync(scope.CompanyNetworkId, ct);
        Dictionary<string, string> names = await LoadUserNamesAsync(
            rows.Select(r => r.RequestedByUserId)
                .Concat(rows.SelectMany(r => r.Approvals.Select(a => a.PartnerUserId)))
                .Distinct(StringComparer.Ordinal),
            ct);

        List<CompanySettingsChangeRequestListItem> items = rows.Select(r =>
        {
            CompanySettingsChangeApproval? mine = r.Approvals
                .FirstOrDefault(a => a.PartnerUserId == user.Id);
            return new CompanySettingsChangeRequestListItem
            {
                Id = r.Id,
                Summary = r.Summary ?? "",
                Status = r.Status,
                StatusLabel = StatusLabel(r.Status),
                IsInitialSetup = r.IsInitialSetup,
                CreatedAtUtc = r.CreatedAtUtc,
                RequestedBy = names.GetValueOrDefault(r.RequestedByUserId, r.RequestedByUserId),
                CanDecide = r.Status == CompanySettingsChangeStatus.Pending
                    && mine?.Decision == CompanySettingsApprovalDecision.Pending,
                MyDecision = mine?.Decision,
                ApprovalLines = r.Approvals
                    .OrderBy(a => a.PartnerUserId)
                    .Select(a =>
                        $"{names.GetValueOrDefault(a.PartnerUserId, a.PartnerUserId)}: {DecisionLabel(a.Decision)}")
                    .ToList()
            };
        }).ToList();

        ViewBag.SetupCompleted = await _settings.IsSetupCompletedAsync(scope.CompanyNetworkId, ct);
        return View(items);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide(int id, bool approve, string? note, CancellationToken ct)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        CompanySettingsChangeRequest? request = await _context.CompanySettingsChangeRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id && r.CompanyNetworkId == scope.CompanyNetworkId, ct);
        if (request == null)
        {
            TempData["Error"] = "الطلب غير موجود.";
            return RedirectToAction(nameof(ChangeRequests));
        }

        (bool ok, string message) = await _settings.DecideAsync(id, user.Id, approve, note, ct);
        TempData[ok ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(ChangeRequests));
    }

    private async Task<CompanySettingsFormViewModel> BuildFormAsync(
        CompanyBusinessScopeHelper.CompanyScope scope,
        bool isInitialSetup,
        ApplicationUser? currentUser,
        CancellationToken ct)
    {
        CompanySettingsSnapshot snap = await _settings.GetSnapshotAsync(scope.CompanyNetworkId, ct);
        CompanySettingsFormViewModel model = new()
        {
            CompanyName = scope.CompanyNetworkName,
            IsInitialSetup = isInitialSetup,
            SetupCompleted = snap.Settings.SetupCompleted,
            PendingChangeRequestId = snap.PendingChangeRequest?.Id,
            PendingSummary = snap.PendingChangeRequest?.Summary,
            OwnershipType = snap.Settings.OwnershipType,
            DistributionFeePercent = snap.Settings.DistributionFeePercent,
            ZakatEnabledSyp = snap.Zakat.EnabledSyp,
            ZakatEnabledUsd = snap.Zakat.EnabledUsd,
            ZakatBasis = snap.Zakat.Basis,
            ZakatAmountOrRateSyp = snap.Zakat.AmountOrRateSyp,
            ZakatAmountOrRateUsd = snap.Zakat.AmountOrRateUsd,
            ZakatFrequency = snap.Zakat.Frequency,
            EligibleAdmins = await LoadEligibleAdminsAsync(scope.CompanyNetworkId, ct),
            Partners = snap.Partners.Select(p => new CompanyPartnerInputModel
            {
                UserId = p.UserId,
                DisplayName = p.DisplayName,
                SharePercent = p.SharePercent,
                IsFounder = p.IsFounder
            }).ToList()
        };

        if (model.Partners.Count == 0 && currentUser != null)
        {
            model.Partners.Add(new CompanyPartnerInputModel
            {
                UserId = currentUser.Id,
                UserLoginOrEmail = currentUser.UserName ?? currentUser.Email,
                DisplayName = currentUser.FullName ?? currentUser.UserName ?? "المؤسس",
                SharePercent = 100,
                IsFounder = true
            });
        }

        foreach (CompanyPartnerInputModel p in model.Partners.Where(x => !string.IsNullOrEmpty(x.UserId)))
        {
            ApplicationUser? u = await _userManager.FindByIdAsync(p.UserId!);
            if (u != null)
            {
                p.UserLoginOrEmail ??= u.UserName ?? u.Email;
            }
        }

        return model;
    }

    private async Task<CompanySettingsPayload?> BuildPayloadAsync(
        int companyNetworkId,
        ApplicationUser actor,
        CompanySettingsFormViewModel model,
        CancellationToken ct)
    {
        List<CompanyPartnerInputModel> rows = (model.Partners ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p.UserId) || !string.IsNullOrWhiteSpace(p.UserLoginOrEmail))
            .ToList();

        if (model.OwnershipType == CompanyOwnershipType.Sole)
        {
            rows =
            [
                new CompanyPartnerInputModel
                {
                    UserId = actor.Id,
                    UserLoginOrEmail = actor.UserName ?? actor.Email,
                    DisplayName = string.IsNullOrWhiteSpace(rows.FirstOrDefault()?.DisplayName)
                        ? (actor.FullName ?? actor.UserName ?? "المالك")
                        : rows[0].DisplayName,
                    SharePercent = 100,
                    IsFounder = true
                }
            ];
        }

        List<CompanyPartnerPayloadItem> partners = [];
        foreach (CompanyPartnerInputModel row in rows)
        {
            ApplicationUser? user = null;
            if (!string.IsNullOrWhiteSpace(row.UserId))
            {
                user = await _userManager.FindByIdAsync(row.UserId.Trim());
            }

            if (user == null && !string.IsNullOrWhiteSpace(row.UserLoginOrEmail))
            {
                string key = row.UserLoginOrEmail.Trim();
                user = await _userManager.FindByNameAsync(key)
                    ?? await _userManager.FindByEmailAsync(key);
            }

            if (user == null)
            {
                ModelState.AddModelError(string.Empty,
                    $"تعذر العثور على حساب الشريك: {row.UserLoginOrEmail ?? row.DisplayName}");
                continue;
            }

            partners.Add(new CompanyPartnerPayloadItem
            {
                UserId = user.Id,
                DisplayName = string.IsNullOrWhiteSpace(row.DisplayName)
                    ? (user.FullName ?? user.UserName ?? user.Id)
                    : row.DisplayName!.Trim(),
                SharePercent = row.SharePercent,
                IsFounder = row.IsFounder || user.Id == actor.Id
            });
        }

        if (!ModelState.IsValid || partners.Count == 0)
        {
            if (partners.Count == 0 && ModelState.ErrorCount == 0)
            {
                ModelState.AddModelError(string.Empty, "أضف شريكاً واحداً على الأقل.");
            }

            return null;
        }

        return new CompanySettingsPayload
        {
            OwnershipType = model.OwnershipType,
            DistributionFeePercent = model.DistributionFeePercent,
            ZakatEnabledSyp = model.ZakatEnabledSyp,
            ZakatEnabledUsd = model.ZakatEnabledUsd,
            ZakatBasis = model.ZakatBasis,
            ZakatAmountOrRateSyp = model.ZakatAmountOrRateSyp,
            ZakatAmountOrRateUsd = model.ZakatAmountOrRateUsd,
            ZakatFrequency = model.ZakatFrequency,
            Partners = partners
        };
    }

    private async Task<List<CompanyPartnerCandidateViewModel>> LoadEligibleAdminsAsync(
        int companyNetworkId,
        CancellationToken ct)
    {
        List<ApplicationUser> admins = (await _userManager.GetUsersInRoleAsync(RoleNames.NetworkAdministrator))
            .Where(u => u.IsActive && u.NetworkId == companyNetworkId)
            .OrderBy(u => u.FullName ?? u.UserName)
            .ToList();

        return admins.Select(u => new CompanyPartnerCandidateViewModel
        {
            UserId = u.Id,
            UserName = u.UserName ?? u.Email ?? u.Id,
            DisplayLabel = $"{u.FullName ?? u.UserName} ({u.UserName ?? u.Email})"
        }).ToList();
    }

    private async Task<string> OwnershipLabelAsync(int companyNetworkId, CancellationToken ct)
    {
        CompanySettingsSnapshot snap = await _settings.GetSnapshotAsync(companyNetworkId, ct);
        return snap.Settings.OwnershipType == CompanyOwnershipType.MultiPartner
            ? "متعدد الشركاء"
            : "ملكية فردية";
    }

    private async Task<Dictionary<string, string>> LoadUserNamesAsync(
        IEnumerable<string> userIds,
        CancellationToken ct)
    {
        List<string> ids = userIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return await _context.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(
                u => u.Id,
                u => u.FullName ?? u.UserName ?? u.Email ?? u.Id,
                StringComparer.Ordinal,
                ct);
    }

    private async Task<CompanyBusinessScopeHelper.CompanyScope?> ResolveScopeAsync() =>
        await CompanyBusinessScopeHelper.ResolveAsync(HttpContext, _context, _userManager, User);

    private async Task<(CompanyBusinessScopeHelper.CompanyScope? Scope, IActionResult? Redirect)> ResolveHubScopeAsync(
        CancellationToken ct)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            return (null, RedirectToAction("Index", "Network"));
        }

        if (!await _settings.IsSetupCompletedAsync(scope.CompanyNetworkId, ct))
        {
            return (null, RedirectToAction(nameof(Setup)));
        }

        return (scope, null);
    }

    private async Task<CompanySettingsHubViewModel> BuildHubAsync(
        CompanyBusinessScopeHelper.CompanyScope scope,
        string userId,
        CancellationToken ct)
    {
        Network? network = await _context.Networks.AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == scope.CompanyNetworkId, ct);

        int visibleSocial = await _context.CompanySocialLinks.AsNoTracking()
            .CountAsync(x => x.CompanyNetworkId == scope.CompanyNetworkId && x.IsVisibleToClients, ct);
        int visibleComplaints = await _context.CompanyComplaintContacts.AsNoTracking()
            .CountAsync(x => x.CompanyNetworkId == scope.CompanyNetworkId && x.IsVisibleToClients, ct);

        CompanyDocumentAppearance? docs = await _context.CompanyDocumentAppearances.AsNoTracking()
            .FirstOrDefaultAsync(a => a.CompanyNetworkId == scope.CompanyNetworkId, ct);

        Models.Business.CompanySettings? settings = await _context.CompanySettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.CompanyNetworkId == scope.CompanyNetworkId, ct);

        return new CompanySettingsHubViewModel
        {
            CompanyName = scope.CompanyNetworkName,
            SetupCompleted = true,
            PendingApprovalsCount = await _settings.CountPendingApprovalsForUserAsync(
                scope.CompanyNetworkId, userId, ct),
            OwnershipTypeLabel = await OwnershipLabelAsync(scope.CompanyNetworkId, ct),
            LogoPath = network?.LogoPath,
            Governorates = network?.Governorates,
            NetworkStatusLabel = network?.Status switch
            {
                NetworkStatus.Active => "نشطة",
                NetworkStatus.Inactive => "معطّلة",
                NetworkStatus.UnderConstruction => "قيد الإنشاء",
                _ => network?.Status.ToString() ?? "—"
            },
            VisibleSocialCount = visibleSocial,
            VisibleComplaintCount = visibleComplaints,
            SmartPayEnabled = settings?.SmartPayEnabled == true,
            HasDocumentLogo = !string.IsNullOrWhiteSpace(docs?.CustomLogoPath)
                || !string.IsNullOrWhiteSpace(network?.LogoPath),
            HasDocumentStamp = !string.IsNullOrWhiteSpace(docs?.StampImagePath),
            ActiveSection = ViewBag.HubActiveSection as string ?? "overview"
        };
    }

    private JsonResult PartnerJson(bool success, string message, object? data = null) =>
        Json(new { success, message, data });

    private static string StatusLabel(CompanySettingsChangeStatus status) => status switch
    {
        CompanySettingsChangeStatus.Pending => "معلّق",
        CompanySettingsChangeStatus.Approved => "معتمد",
        CompanySettingsChangeStatus.Rejected => "مرفوض",
        CompanySettingsChangeStatus.Cancelled => "ملغى",
        _ => status.ToString()
    };

    private static string DecisionLabel(CompanySettingsApprovalDecision decision) => decision switch
    {
        CompanySettingsApprovalDecision.Pending => "بانتظار",
        CompanySettingsApprovalDecision.Approved => "موافق",
        CompanySettingsApprovalDecision.Rejected => "رافض",
        _ => decision.ToString()
    };
}
