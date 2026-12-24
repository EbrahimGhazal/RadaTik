using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Data;
using RadaTik.Domain.CollectionPoint;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.Approvals;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using RadaTik.Services.Payments;

namespace RadaTik.Services.NewSubscriberWizard;

public sealed class NewSubscriberWizardOrchestrator
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IMikroTikPppoeUserService _mikroTikService;
    private readonly ISubscriberInstallationInvoiceService _invoiceService;
    private readonly IUsageBasedSubscriptionChargeService _usageChargeService;
    private readonly IEmployeeServiceApprovalRequestService _approvalRequests;
    private readonly IErpCustomerLinkService _erpCustomers;
    private readonly IClientPhoneDuplicateService _phoneDuplicates;
    private readonly ISmartPaySettingsService _smartPaySettings;
    private readonly ILogger<NewSubscriberWizardOrchestrator> _logger;

    public NewSubscriberWizardOrchestrator(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IMikroTikPppoeUserService mikroTikService,
        ISubscriberInstallationInvoiceService invoiceService,
        IUsageBasedSubscriptionChargeService usageChargeService,
        IEmployeeServiceApprovalRequestService approvalRequests,
        IErpCustomerLinkService erpCustomers,
        IClientPhoneDuplicateService phoneDuplicates,
        ISmartPaySettingsService smartPaySettings,
        ILogger<NewSubscriberWizardOrchestrator> logger)
    {
        _context = context;
        _userManager = userManager;
        _mikroTikService = mikroTikService;
        _invoiceService = invoiceService;
        _usageChargeService = usageChargeService;
        _approvalRequests = approvalRequests;
        _erpCustomers = erpCustomers;
        _phoneDuplicates = phoneDuplicates;
        _smartPaySettings = smartPaySettings;
        _logger = logger;
    }

    private async Task ApplyDefaultOrUnifiedExpirationAsync(Client client, int networkId, CancellationToken ct)
    {
        SmartPayCompanyOptions options =
            await _smartPaySettings.GetOptionsForNetworkAsync(networkId, ct);
        UnifiedSubscriptionEnd? unified = options.EffectiveUnifiedEnd;
        if (!client.AccountExpirationDate.HasValue)
        {
            client.AccountExpirationDate =
                SubscriptionRenewalMath.ResolveDefaultNewClientExpiration(DateTime.Now, unified);
            return;
        }

        if (unified.HasValue
            && client.AccountExpirationDate.Value.TimeOfDay == TimeSpan.Zero)
        {
            client.AccountExpirationDate =
                SubscriptionRenewalMath.ApplyUnifiedEndTime(client.AccountExpirationDate.Value, unified.Value);
        }
    }

    public sealed class CreateSubscriberResult
    {
        public bool Success { get; init; }
        public string? ErrorMessage { get; init; }
        public int? ClientId { get; init; }
        public int? InvoiceId { get; init; }
        public bool RequiresManagerApproval { get; init; }
        public bool MikroTikSynced { get; init; } = true;
        public string? MikroTikWarning { get; init; }
    }

    public async Task<CreateSubscriberResult> CreateSubscriberAsync(
        Client client,
        ApplicationUser actor,
        int networkId,
        NewSubscriberWizardPath path,
        string? dbUserName,
        string? dbPassword,
        bool acknowledgeOtherCompanyPhone = false,
        CancellationToken cancellationToken = default)
    {
        ClientPhoneDuplicateResult phoneDup = await _phoneDuplicates.CheckAsync(
            client.PhoneNumber,
            networkId,
            excludeClientId: null,
            cancellationToken);
        if (phoneDup.BlocksSave)
        {
            return new CreateSubscriberResult { Success = false, ErrorMessage = phoneDup.Message };
        }

        if (phoneDup.RequiresOtherCompanyAcknowledgement && !acknowledgeOtherCompanyPhone)
        {
            return new CreateSubscriberResult { Success = false, ErrorMessage = phoneDup.Message };
        }

        ClientPhoneDuplicateResult sidDup = await _phoneDuplicates.CheckSidAsync(
            client.SID,
            networkId,
            excludeClientId: null,
            cancellationToken);
        if (sidDup.BlocksSave)
        {
            return new CreateSubscriberResult { Success = false, ErrorMessage = sidDup.Message };
        }

        if (sidDup.RequiresOtherCompanyAcknowledgement && !acknowledgeOtherCompanyPhone)
        {
            return new CreateSubscriberResult { Success = false, ErrorMessage = sidDup.Message };
        }

        Profile? profile = await _context.Profiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p =>
                p.Id == client.ProfileId &&
                p.IsActive &&
                (client.MikroTikServerId.HasValue
                    ? p.MikroTikServerId == client.MikroTikServerId
                    : p.NetworkId == networkId),
                cancellationToken);
        if (profile == null)
        {
            return new CreateSubscriberResult
            {
                Success = false,
                ErrorMessage = client.MikroTikServerId.HasValue
                    ? "البروفايل المحدد لا يتبع خادم MikroTik المختار."
                    : "البروفايل المحدد غير موجود في هذه الشبكة."
            };
        }

        if (path != NewSubscriberWizardPath.TowerDirect && !client.ReceiverId.HasValue)
        {
            return new CreateSubscriberResult { Success = false, ErrorMessage = "يجب تحديد اللاقط لهذا المسار." };
        }

        if (path == NewSubscriberWizardPath.SharedSelectReceiver && client.ReceiverId.HasValue)
        {
            bool receiverOk = await _context.Receivers
                .AsNoTracking()
                .AnyAsync(r =>
                    r.Id == client.ReceiverId &&
                    (r.NetworkId == networkId
                     || r.Sector.NetworkId == networkId
                     || (r.Sector.MikroTikServer != null && r.Sector.MikroTikServer.NetworkId == networkId)),
                    cancellationToken);
            if (!receiverOk)
            {
                return new CreateSubscriberResult
                {
                    Success = false,
                    ErrorMessage = "اللاقط المحدد غير متاح في هذه الشبكة."
                };
            }
        }

        if (path is NewSubscriberWizardPath.PrivateNewReceiver or NewSubscriberWizardPath.ExistingReceiverFromList
            && client.ReceiverId.HasValue)
        {
            bool isShared = await _context.Clients
                .AsNoTracking()
                .AnyAsync(c => c.ReceiverId == client.ReceiverId && c.NetworkId == networkId, cancellationToken);
            if (isShared && path == NewSubscriberWizardPath.PrivateNewReceiver)
            {
                return new CreateSubscriberResult
                {
                    Success = false,
                    ErrorMessage = "هذا اللاقط مستخدم من مشترك آخر. استخدم مسار اللاقط المشترك."
                };
            }
        }

        IList<string> roles = await _userManager.GetRolesAsync(actor);
        bool isEmployee = (roles.Contains(RoleNames.CompanyEmployee) || roles.Contains(RoleNames.EmployeeLegacy))
                          && !roles.Contains(RoleNames.NetworkAdministrator);

        client.ProfileName = profile.Name;
        client.NetworkId = networkId;
        client.CreatedDate = DateTime.Now;
        client.LastUpdated = DateTime.Now;
        client.Occupation = string.IsNullOrWhiteSpace(client.Occupation) ? null : client.Occupation.Trim();
        client.Workplace = string.IsNullOrWhiteSpace(client.Workplace) ? null : client.Workplace.Trim();
        if (isEmployee)
        {
            client.VipBenefitKind = ClientVipBenefitKind.None;
            client.VipDiscountPercent = 0m;
        }

        ClientVipAssignment.NormalizeNew(client, DateTime.Now);

        if (isEmployee)
        {
            return await CreatePendingSubscriberAsync(client, actor, networkId, path, dbUserName, dbPassword, cancellationToken);
        }

        return await CreateActiveSubscriberAsync(client, actor, networkId, path, dbUserName, dbPassword, cancellationToken);
    }

    private async Task<CreateSubscriberResult> CreatePendingSubscriberAsync(
        Client client,
        ApplicationUser actor,
        int networkId,
        NewSubscriberWizardPath path,
        string? dbUserName,
        string? dbPassword,
        CancellationToken cancellationToken)
    {
        string? duplicateMessage = await ValidateCompanyScopedDuplicateSubscriberAsync(client, networkId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(duplicateMessage))
        {
            return new CreateSubscriberResult { Success = false, ErrorMessage = duplicateMessage };
        }

        string? portalConflict = await EnsurePortalUserNameAvailableAsync(client.UserName, cancellationToken);
        if (!string.IsNullOrWhiteSpace(portalConflict))
        {
            return new CreateSubscriberResult { Success = false, ErrorMessage = portalConflict };
        }

        if (!ClientPasswordRules.TryResolvePortalPassword(dbPassword, client.Password, out _, out string pendingPortalPasswordError))
        {
            return new CreateSubscriberResult { Success = false, ErrorMessage = pendingPortalPasswordError };
        }

        client.IsActive = false;
        client.ConnectionStatus = EmployeeApprovalStates.PendingClientConnectionStatus;
        await ApplyDefaultOrUnifiedExpirationAsync(client, networkId, cancellationToken);
        client.ServiceStartDate ??= DateTime.Now.Date;
        client.LastRenewalDate = DateTime.Now.Date;

        _context.Clients.Add(client);
        await _context.SaveChangesAsync(cancellationToken);
        await _erpCustomers.EnsureForClientAsync(client, actor.Id, cancellationToken);

        string requestNotes = EmployeeApprovalRequestHelper.BuildClientCreate(client.Id, dbUserName, dbPassword);
        decimal expectedCharge = await ResolveExpectedClientCreateChargeAsync(networkId);
        await _approvalRequests.CreatePendingAsync(
            networkId,
            actor.Id,
            FeatureKeys.Clients,
            requestNotes,
            expectedCharge,
            cancellationToken);

        int invoiceId = await _invoiceService.CreateDraftInitialSetupInvoiceAsync(client, path, actor.Id, cancellationToken);

        return new CreateSubscriberResult
        {
            Success = true,
            ClientId = client.Id,
            InvoiceId = invoiceId,
            RequiresManagerApproval = true
        };
    }

    private async Task<CreateSubscriberResult> CreateActiveSubscriberAsync(
        Client client,
        ApplicationUser actor,
        int networkId,
        NewSubscriberWizardPath path,
        string? dbUserName,
        string? dbPassword,
        CancellationToken cancellationToken)
    {
        string? duplicateMessage = await ValidateCompanyScopedDuplicateSubscriberAsync(client, networkId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(duplicateMessage))
        {
            return new CreateSubscriberResult { Success = false, ErrorMessage = duplicateMessage };
        }

        string? portalConflict = await EnsurePortalUserNameAvailableAsync(client.UserName, cancellationToken);
        if (!string.IsNullOrWhiteSpace(portalConflict))
        {
            return new CreateSubscriberResult { Success = false, ErrorMessage = portalConflict };
        }

        if (!string.IsNullOrWhiteSpace(dbUserName)
            && !string.Equals(dbUserName.Trim(), client.UserName?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            string? dbPortalConflict = await EnsurePortalUserNameAvailableAsync(dbUserName, cancellationToken);
            if (!string.IsNullOrWhiteSpace(dbPortalConflict))
            {
                return new CreateSubscriberResult { Success = false, ErrorMessage = dbPortalConflict };
            }
        }

        if (client.ReceiverId.HasValue && client.ReceiverId.Value <= 0)
        {
            client.ReceiverId = null;
        }

        if (path == NewSubscriberWizardPath.TowerDirect)
        {
            client.ReceiverId = null;
        }

        if (!ClientPasswordRules.TryResolvePortalPassword(dbPassword, client.Password, out _, out string portalPasswordError))
        {
            return new CreateSubscriberResult { Success = false, ErrorMessage = portalPasswordError };
        }

        try
        {
            Network? selectedNetwork = await _context.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == networkId, cancellationToken);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId;

            UsageImportChargeEstimate chargeEstimate = await _usageChargeService.EstimateImportChargeAsync(
                companyNetworkId,
                PricingChargeUnit.PerSubscriber,
                1);
            if (chargeEstimate.RequiredAmountSyp > 0m && chargeEstimate.WalletBalance < chargeEstimate.RequiredAmountSyp)
            {
                return new CreateSubscriberResult
                {
                    Success = false,
                    ErrorMessage =
                        $"رصيد محفظة الشركة غير كافٍ. المطلوب {chargeEstimate.RequiredAmountSyp:N2} ل.س.ج والرصيد {chargeEstimate.WalletBalance:N2} ل.س.ج."
                };
            }

            int invoiceId;
            await using (IDbContextTransaction transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
            {
                client.ConnectionStatus = client.IsActive ? "مفعل" : "معطل";
                await ApplyDefaultOrUnifiedExpirationAsync(client, networkId, cancellationToken);
                client.ServiceStartDate ??= DateTime.Now.Date;
                client.LastRenewalDate = DateTime.Now.Date;

                _context.Clients.Add(client);
                await _context.SaveChangesAsync(cancellationToken);
                await _erpCustomers.EnsureForClientAsync(client, actor.Id, cancellationToken);

                invoiceId = await _invoiceService.CreateDraftInitialSetupInvoiceAsync(client, path, actor.Id, cancellationToken);

                string? normalizedDbUserName = string.IsNullOrWhiteSpace(dbUserName) ? client.UserName : dbUserName.Trim();
                if (!ClientPasswordRules.TryResolvePortalPassword(
                        dbPassword,
                        client.Password,
                        out string normalizedDbPassword,
                        out string innerPortalPasswordError))
                {
                    throw new InvalidOperationException(innerPortalPasswordError);
                }
                string userEmail = !string.IsNullOrWhiteSpace(normalizedDbUserName) && normalizedDbUserName.Contains("@")
                    ? normalizedDbUserName
                    : $"{normalizedDbUserName}@radatik.local";

                ApplicationUser newUser = new ApplicationUser
                {
                    UserName = normalizedDbUserName,
                    Email = userEmail,
                    FullName = client.Name,
                    PhoneNumber = client.PhoneNumber,
                    CreatedDate = DateTime.Now,
                    IsActive = client.IsActive,
                    ClientId = client.Id,
                    NetworkId = networkId,
                    MustChangePassword = true
                };

                IdentityResult createResult = await _userManager.CreateAsync(newUser, normalizedDbPassword);
                if (!createResult.Succeeded)
                {
                    throw new Exception(string.Join(", ", createResult.Errors.Select(e => e.Description)));
                }

                await _userManager.AddToRoleAsync(newUser, "Client");
                await transaction.CommitAsync(cancellationToken);
            }

            await _usageChargeService.ChargeUsageIncreaseAsync(companyNetworkId, actor.Id, PricingChargeUnit.PerSubscriber);

            bool mikroTikSynced = !client.MikroTikServerId.HasValue;
            string? mikroTikWarning = null;
            if (client.MikroTikServerId.HasValue)
            {
                try
                {
                    await _mikroTikService.AddPPPoEUser(client, cancellationToken);
                    mikroTikSynced = true;
                }
                catch (Exception mikroTikEx) when (MikroTikApiSupport.IsAlreadyExistsMessage(mikroTikEx))
                {
                    mikroTikSynced = true;
                }
                catch (Exception mikroTikEx)
                {
                    mikroTikSynced = false;
                    mikroTikWarning =
                        "تم حفظ المشترك في النظام، لكن تعذر إضافته على سيرفر MikroTik الآن. سيحاول النظام المزامنة تلقائياً خلال ثوانٍ. "
                        + MikroTikErrorFormatter.Format("سبب الاتصال", mikroTikEx.Message);
                    _logger.LogWarning(
                        mikroTikEx,
                        "Wizard saved client {ClientId}/{UserName} but MikroTik add failed; background sync will retry",
                        client.Id,
                        client.UserName);
                }
            }

            return new CreateSubscriberResult
            {
                Success = true,
                ClientId = client.Id,
                InvoiceId = invoiceId,
                MikroTikSynced = mikroTikSynced,
                MikroTikWarning = mikroTikWarning
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Wizard subscriber create failed for {UserName}", client.UserName);
            return new CreateSubscriberResult { Success = false, ErrorMessage = ex.Message };
        }
    }

    /// <summary>
    /// إذا بقي حساب بوابة يتيماً بعد حذف المشترك، نحذفه لنسمح بإعادة استخدام الاسم.
    /// </summary>
    private async Task<string?> EnsurePortalUserNameAvailableAsync(
        string? userName,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userName))
        {
            return null;
        }

        ApplicationUser? existing = await _userManager.FindByNameAsync(userName.Trim());
        if (existing == null)
        {
            return null;
        }

        bool clientMissing = !existing.ClientId.HasValue
            || !await _context.Clients.AsNoTracking()
                .AnyAsync(c => c.Id == existing.ClientId.Value, cancellationToken);
        if (!clientMissing)
        {
            return "اسم المستخدم موجود مسبقاً.";
        }

        IList<string> roles = await _userManager.GetRolesAsync(existing);
        bool hasNonClientRole = roles.Any(role =>
            !string.Equals(role, RoleNames.Client, StringComparison.OrdinalIgnoreCase));
        if (hasNonClientRole)
        {
            return "اسم المستخدم موجود مسبقاً.";
        }

        IdentityResult deleteResult = await _userManager.DeleteAsync(existing);
        if (!deleteResult.Succeeded)
        {
            _logger.LogWarning(
                "Could not remove orphan portal user {UserId}/{UserName}: {Errors}",
                existing.Id,
                existing.UserName,
                string.Join(", ", deleteResult.Errors.Select(e => e.Description)));
            return "اسم المستخدم موجود مسبقاً.";
        }

        _logger.LogInformation(
            "Removed orphan portal user {UserId}/{UserName} so the subscriber username can be reused",
            existing.Id,
            existing.UserName);
        return null;
    }

    private async Task<string?> ValidateCompanyScopedDuplicateSubscriberAsync(
        Client client,
        int networkId,
        CancellationToken cancellationToken)
    {
        string normalizedUserName = (client.UserName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalizedUserName))
        {
            return null;
        }

        int companyNetworkId = await ResolveCompanyNetworkIdAsync(networkId, cancellationToken);
        int[] companyNetworkIds = await _context.Networks
            .AsNoTracking()
            .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
            .Select(n => n.Id)
            .ToArrayAsync(cancellationToken);

        if (companyNetworkIds.Length == 0)
        {
            companyNetworkIds = [networkId];
        }

        Client? existingClient = await _context.Clients
            .AsNoTracking()
            .Where(c => c.UserName != null && c.UserName.Trim() == normalizedUserName)
            .Where(c => c.NetworkId.HasValue && companyNetworkIds.Contains(c.NetworkId.Value))
            .OrderByDescending(c => c.CreatedDate)
            .FirstOrDefaultAsync(cancellationToken);

        if (existingClient == null)
        {
            return null;
        }

        int? existingServerId = existingClient.MikroTikServerId;
        int? requestedServerId = client.MikroTikServerId;
        if (existingServerId.HasValue && requestedServerId.HasValue && existingServerId.Value == requestedServerId.Value)
        {
            return "الحساب موجود مسبقاً على نفس السيرفر ولا يمكن إضافته مرة أخرى.";
        }

        string existingServerName = await ResolveServerNameAsync(existingServerId, cancellationToken);
        return $"الحساب موجود مسبقاً ضمن نفس الشركة على السيرفر: {existingServerName}. لا يمكن إضافته مرة ثانية.";
    }

    private async Task<int> ResolveCompanyNetworkIdAsync(int networkId, CancellationToken cancellationToken)
    {
        Network? selectedNetwork = await _context.Networks
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == networkId, cancellationToken);

        return selectedNetwork?.ParentNetworkId ?? networkId;
    }

    private async Task<string> ResolveServerNameAsync(int? serverId, CancellationToken cancellationToken)
    {
        if (!serverId.HasValue)
        {
            return "غير محدد";
        }

        string? serverName = await _context.MikroTikServers
            .AsNoTracking()
            .Where(s => s.Id == serverId.Value)
            .Select(s => s.Name)
            .FirstOrDefaultAsync(cancellationToken);

        return string.IsNullOrWhiteSpace(serverName)
            ? $"المعرف {serverId.Value}"
            : serverName;
    }

    private async Task<decimal> ResolveExpectedClientCreateChargeAsync(int networkId)
    {
        Network? network = await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == networkId);
        int companyNetworkId = network?.ParentNetworkId ?? networkId;
        UsageImportChargeEstimate estimate = await _usageChargeService.EstimateImportChargeAsync(
            companyNetworkId,
            PricingChargeUnit.PerSubscriber,
            1);
        return estimate.RequiredAmountSyp;
    }
}
