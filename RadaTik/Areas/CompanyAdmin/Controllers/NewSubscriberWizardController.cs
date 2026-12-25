using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using RadaTik.Areas.CompanyAdmin.ViewModels;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.Services.Clients;
using global::RadaTik.Services.NewSubscriberWizard;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.CompanyEmployee},{RoleNames.EmployeeLegacy}")]
[RequirePermission("Clients.Create")]
public partial class NewSubscriberWizardController : Controller
{
    private sealed record WizardProfileOptionJson(int id, string? name);

    private sealed record WizardSectorOptionJson(int id, string? name);

    private sealed record WizardSharedReceiverOptionJson(int id, string? name, string? sectorName, string? serverName);

    private string CurrentArea => RouteData.Values["area"]?.ToString() ?? "CompanyAdmin";

    private bool IsEmployeeArea =>
        string.Equals(CurrentArea, "CompanyEmployee", StringComparison.OrdinalIgnoreCase);

    private string WizardRouteName =>
        IsEmployeeArea ? "employee-new-subscriber-wizard" : "networkManager-new-subscriber-wizard";

    /// <summary>
    /// Views live under CompanyAdmin; CompanyEmployee inherits this controller and must use the same paths
    /// (otherwise Razor looks only under Areas/CompanyEmployee/Views and fails with "view Start was not found").
    /// </summary>
    private const string WizardViewsRoot = "~/Areas/CompanyAdmin/Views/NewSubscriberWizard/";

    private ViewResult WizardView(string viewName, object? model = null)
    {
        ViewData["WizardRoute"] = WizardRouteName;
        ViewData["WizardArea"] = CurrentArea;
        return model is null
            ? View(WizardViewsRoot + viewName + ".cshtml")
            : View(WizardViewsRoot + viewName + ".cshtml", model);
    }

    private RedirectToRouteResult WizardRedirect(string action, object? routeValues = null)
    {
        RouteValueDictionary values = routeValues is null
            ? new RouteValueDictionary()
            : new RouteValueDictionary(routeValues);
        values["action"] = action;
        return RedirectToRoute(WizardRouteName, values);
    }

    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly NewSubscriberWizardOrchestrator _orchestrator;
    private readonly ISubscriberInstallationInvoiceService _invoiceService;
    private readonly SubscriberInstallationWarehouseLinkService _warehouseLinkService;
    private readonly IClientFormLookupService _formLookup;
    private readonly global::RadaTik.Services.Payments.ISmartPaySettingsService _smartPaySettings;
    private readonly IClientNationalIdImageService _nationalIdImages;

    public NewSubscriberWizardController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        NewSubscriberWizardOrchestrator orchestrator,
        ISubscriberInstallationInvoiceService invoiceService,
        SubscriberInstallationWarehouseLinkService warehouseLinkService,
        IClientFormLookupService formLookup,
        global::RadaTik.Services.Payments.ISmartPaySettingsService smartPaySettings,
        IClientNationalIdImageService nationalIdImages)
    {
        _context = context;
        _userManager = userManager;
        _orchestrator = orchestrator;
        _invoiceService = invoiceService;
        _warehouseLinkService = warehouseLinkService;
        _formLookup = formLookup;
        _smartPaySettings = smartPaySettings;
        _nationalIdImages = nationalIdImages;
    }

    /// <summary>Canonical entry URL: /networkManager/Clients/wizard and /wizard/Index.</summary>
    [HttpGet]
    public Task<IActionResult> Index(int? receiverId) => Start(receiverId);

    [HttpGet]
    public async Task<IActionResult> Start(int? receiverId)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = CurrentArea });
        }

        if (receiverId.HasValue && receiverId.Value > 0)
        {
            var receiverMeta = await _context.Receivers
                .AsNoTracking()
                .Where(r => r.Id == receiverId.Value && r.NetworkId == networkId.Value)
                .Select(r => new { r.IsActive, r.SectorId, ServerId = r.Sector.MikroTikServerId })
                .FirstOrDefaultAsync();
            if (receiverMeta == null)
            {
                TempData["Error"] = "اللاقط غير موجود في هذه الشبكة.";
                return WizardRedirect(nameof(Index));
            }

            if (!receiverMeta.IsActive)
            {
                TempData["Info"] = "اللاقط بانتظار موافقة المدير. يمكنك متابعة بيانات المشترك الآن؛ التفعيل بعد الاعتماد.";
            }

            HttpContext.Session.SetWizardState(new NewSubscriberWizardState
            {
                Path = NewSubscriberWizardPath.PrivateNewReceiver,
                ReceiverId = receiverId.Value,
                SectorId = receiverMeta.SectorId,
                MikroTikServerId = receiverMeta.ServerId
            });
            return WizardRedirect(nameof(Subscriber));
        }

        NewSubscriberWizardStartViewModel vm = new()
        {
            Receivers = await LoadReceiverOptionsAsync(networkId.Value)
        };
        ViewData["Title"] = "إضافة مشترك جديد";
        return WizardView("Start", vm);
    }

    [HttpGet]
    public async Task<IActionResult> Resume(int clientId)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return WizardRedirect(nameof(Start));
        }

        Client? client = await _context.Clients
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clientId && c.NetworkId == networkId.Value);
        if (client == null)
        {
            return NotFound();
        }

        SubscriberInstallationInvoice? invoice = await _context.SubscriberInstallationInvoices
            .AsNoTracking()
            .Where(i => i.ClientId == clientId && i.Kind == SubscriberInstallationInvoiceKind.InitialSetup)
            .OrderByDescending(i => i.Id)
            .FirstOrDefaultAsync();

        NewSubscriberWizardPath path = await InferWizardPathAsync(client, networkId.Value);

        NewSubscriberWizardState state = new()
        {
            Path = path,
            ClientId = client.Id,
            InvoiceId = invoice?.Id,
            ReceiverId = client.ReceiverId,
            MikroTikServerId = client.MikroTikServerId
        };
        HttpContext.Session.SetWizardState(state);

        if (invoice == null)
        {
            TempData["Info"] = "لا توجد فاتورة تركيب — أكمل بيانات المشترك أولاً.";
            return WizardRedirect(nameof(Subscriber));
        }

        if (invoice.Status == SubscriberInstallationInvoiceStatus.Draft)
        {
            return WizardRedirect(nameof(Invoice));
        }

        if (invoice.Status is SubscriberInstallationInvoiceStatus.Finalized
            or SubscriberInstallationInvoiceStatus.PartiallyPaid
            or SubscriberInstallationInvoiceStatus.PendingWalletPayment)
        {
            return WizardRedirect(nameof(CollectPayment), new { id = invoice.Id });
        }

        return WizardRedirect(nameof(Complete), new { invoiceId = invoice.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(NewSubscriberWizardPath path, int? existingReceiverId)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = CurrentArea });
        }

        NewSubscriberWizardState state = new() { Path = path };

        switch (path)
        {
            case NewSubscriberWizardPath.TowerDirect:
                HttpContext.Session.SetWizardState(state);
                return WizardRedirect(nameof(Subscriber));

            case NewSubscriberWizardPath.PrivateNewReceiver:
                HttpContext.Session.SetWizardState(state);
                string returnUrl = Url.Action(nameof(Start), "NewSubscriberWizard", new { area = CurrentArea })!;
                return RedirectToAction("Create", "Receiver", new { area = GetReceiverArea(), returnUrl });

            case NewSubscriberWizardPath.SharedSelectReceiver:
                HttpContext.Session.SetWizardState(state);
                return WizardRedirect(nameof(SharedReceiver));

            case NewSubscriberWizardPath.ExistingReceiverFromList:
                if (!existingReceiverId.HasValue || existingReceiverId.Value <= 0)
                {
                    TempData["Error"] = "اختر اللاقط من القائمة.";
                    return WizardRedirect(nameof(Start));
                }

                state.ReceiverId = existingReceiverId.Value;
                state.MikroTikServerId = await _context.Receivers
                    .AsNoTracking()
                    .Where(r => r.Id == existingReceiverId.Value)
                    .Select(r => r.Sector.MikroTikServerId)
                    .FirstOrDefaultAsync();
                HttpContext.Session.SetWizardState(state);
                return WizardRedirect(nameof(Subscriber));

            default:
                TempData["Error"] = "اختر نوع الاتصال.";
                return WizardRedirect(nameof(Start));
        }
    }

    [HttpGet]
    public async Task<IActionResult> SharedReceiver()
    {
        NewSubscriberWizardState? state = HttpContext.Session.GetWizardState();
        if (state?.Path != NewSubscriberWizardPath.SharedSelectReceiver)
        {
            return WizardRedirect(nameof(Start));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction("Index", "Network", new { area = CurrentArea });
        }

        NewSubscriberWizardSharedReceiverViewModel vm = await BuildSharedReceiverViewModelAsync(networkId.Value, state.MikroTikServerId, state.SectorId);
        ViewData["Title"] = "تحديد لاقط مشترك";
        return WizardView("SharedReceiver", vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SharedReceiver(int? mikroTikServerId, int? sectorId, int receiverId)
    {
        NewSubscriberWizardState? state = HttpContext.Session.GetWizardState();
        if (state?.Path != NewSubscriberWizardPath.SharedSelectReceiver)
        {
            return WizardRedirect(nameof(Start));
        }

        if (receiverId <= 0)
        {
            TempData["Error"] = "اختر اللاقط المشترك.";
            return WizardRedirect(nameof(SharedReceiver));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return WizardRedirect(nameof(Start));
        }

        bool receiverOk = await SharedReceiverQuery(networkId.Value, mikroTikServerId, sectorId)
            .AnyAsync(r => r.Id == receiverId);
        if (!receiverOk)
        {
            TempData["Error"] = "اللاقط المحدد غير متاح ضمن السيرفر/المرسل الحالي.";
            return WizardRedirect(nameof(SharedReceiver));
        }

        state.ReceiverId = receiverId;
        state.MikroTikServerId = mikroTikServerId;
        state.SectorId = sectorId;
        HttpContext.Session.SetWizardState(state);
        return WizardRedirect(nameof(Subscriber));
    }

    [HttpGet]
    public async Task<IActionResult> Subscriber()
    {
        NewSubscriberWizardState? state = HttpContext.Session.GetWizardState();
        if (state == null)
        {
            return WizardRedirect(nameof(Start));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return WizardRedirect(nameof(Start));
        }

        var payOptions = await _smartPaySettings.GetOptionsForNetworkAsync(networkId.Value);
        NewSubscriberWizardSubscriberFormModel model = new()
        {
            Path = state.Path,
            ReceiverId = state.ReceiverId,
            MikroTikServerId = state.MikroTikServerId,
            ServiceStartDate = DateTime.Today,
            AccountExpirationDate = global::RadaTik.Domain.CollectionPoint.SubscriptionRenewalMath
                .ResolveDefaultNewClientExpiration(DateTime.Now, payOptions.EffectiveUnifiedEnd),
            IsActive = true
        };
        await LoadSubscriberViewDataAsync(networkId.Value, state, model.MikroTikServerId);
        ViewData["Title"] = "بيانات المشترك الجديد";
        return WizardView("Subscriber", model);
    }

    [HttpGet]
    public async Task<IActionResult> CollectPayment(int id)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return WizardRedirect(nameof(Start));
        }

        SubscriberInstallationInvoice? invoice = await _context.SubscriberInstallationInvoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == id && i.NetworkId == networkId.Value);
        if (invoice == null || invoice.Status != SubscriberInstallationInvoiceStatus.Finalized)
        {
            TempData["Error"] = "الفاتورة غير جاهزة للتحصيل.";
            return WizardRedirect(nameof(Invoice));
        }

        Client? client = await _context.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == invoice.ClientId);
        if (client == null)
        {
            return NotFound();
        }

        if (client.ConnectionStatus == EmployeeApprovalStates.PendingClientConnectionStatus)
        {
            return WizardRedirect(nameof(Complete), new { invoiceId = id, paymentRecorded = false });
        }

        if (invoice.RemainingAmount <= 0m)
        {
            return WizardRedirect(nameof(Complete), new { invoiceId = id, paymentRecorded = true });
        }

        NewSubscriberWizardCollectPaymentViewModel vm = new()
        {
            InvoiceId = invoice.Id,
            ClientId = invoice.ClientId,
            ClientName = invoice.ClientName,
            TotalAmount = invoice.TotalAmount,
            RemainingAmount = invoice.RemainingAmount,
            ClientWalletBalance = client.Balance
        };
        ViewData["Title"] = "تحصيل فاتورة التجهيز";
        return WizardView("CollectPayment", vm);
    }
}
