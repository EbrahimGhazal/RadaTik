using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.Services.Clients;
using global::RadaTik.Services.MikroTik;
using global::RadaTik.Services.PricingPolicies;
using global::RadaTik.Models.Business;
using global::RadaTik.ViewModels.Approvals;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
public partial class EmployeeServiceApprovalsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IMikroTikPppoeUserService _mikroTikService;
    private readonly IUsageBasedSubscriptionChargeService _usageChargeService;
    private readonly ISenderPricingOrchestrator _senderPricingOrchestrator;
    private readonly ISubscriberInstallationInvoiceService _subscriberInstallationInvoiceService;
    private readonly ILogger<EmployeeServiceApprovalsController> _logger;

    public EmployeeServiceApprovalsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IMikroTikPppoeUserService mikroTikService,
        IUsageBasedSubscriptionChargeService usageChargeService,
        ISenderPricingOrchestrator senderPricingOrchestrator,
        ISubscriberInstallationInvoiceService subscriberInstallationInvoiceService,
        ILogger<EmployeeServiceApprovalsController> logger)
    {
        _context = context;
        _userManager = userManager;
        _mikroTikService = mikroTikService;
        _usageChargeService = usageChargeService;
        _senderPricingOrchestrator = senderPricingOrchestrator;
        _subscriberInstallationInvoiceService = subscriberInstallationInvoiceService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? focusRequestId = null)
    {
        ApplicationUser? manager = await _userManager.GetUserAsync(User);
        int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, manager);
        if (!selectedNetworkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToRoute("networkManager-network");
        }

        Network? selectedNetwork = await _context.Networks
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == selectedNetworkId.Value);
        int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId.Value;
        List<int> companyScope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(_context, companyNetworkId);

        List<NetworkServiceRequest> items = await _context.NetworkServiceRequests
            .AsNoTracking()
            .Include(r => r.Network)
            .Include(r => r.RequestedByUser)
            .Where(r =>
                companyScope.Contains(r.NetworkId) &&
                r.Status == NetworkServiceRequestStatus.Pending &&
                (
                    (r.Notes != null && r.Notes.StartsWith("EMP_REQ:")) ||
                    (r.Notes != null && r.Notes.Contains("SECTOR_CREATE_PENDING:"))
                ))
            .OrderByDescending(r => r.RequestedAt)
            .Take(300)
            .ToListAsync();

        ViewBag.FocusRequestId = focusRequestId;
        ViewBag.ApprovalChanges = await BuildApprovalChangesAsync(items, companyScope);
        return View(items);
    }

    private async Task<Dictionary<int, IReadOnlyList<ApprovalFactRow>>> BuildApprovalChangesAsync(
        IReadOnlyList<NetworkServiceRequest> items,
        IReadOnlyCollection<int> companyScope)
    {
        Dictionary<int, IReadOnlyList<ApprovalFactRow>> changes = [];
        List<(int RequestId, int ClientId, ClientApprovalPayload? Payload)> clientEdits = [];
        List<(int RequestId, int ReceiverId, ReceiverEditApprovalPayload? Payload)> receiverEdits = [];

        foreach (NetworkServiceRequest item in items)
        {
            if (!EmployeeApprovalRequestHelper.TryParse(item.Notes, out EmployeeApprovalRequestKind kind, out int entityId, out string? payloadJson)
                || entityId <= 0)
            {
                continue;
            }

            if (kind == EmployeeApprovalRequestKind.ClientEdit)
            {
                clientEdits.Add((item.Id, entityId, EmployeeApprovalRequestHelper.DeserializePayload<ClientApprovalPayload>(payloadJson)));
            }
            else if (kind == EmployeeApprovalRequestKind.ReceiverEdit)
            {
                receiverEdits.Add((item.Id, entityId, EmployeeApprovalRequestHelper.DeserializePayload<ReceiverEditApprovalPayload>(payloadJson)));
            }
        }

        if (clientEdits.Count > 0)
        {
            List<int> clientIds = clientEdits.Select(edit => edit.ClientId).Distinct().ToList();
            Dictionary<int, Client> clients = await _context.Clients
                .AsNoTracking()
                .Where(client => clientIds.Contains(client.Id) && client.NetworkId.HasValue && companyScope.Contains(client.NetworkId.Value))
                .ToDictionaryAsync(client => client.Id);

            HashSet<int> receiverIds = [];
            foreach (var edit in clientEdits)
            {
                if (clients.TryGetValue(edit.ClientId, out Client? client) && client.ReceiverId is > 0)
                {
                    receiverIds.Add(client.ReceiverId.Value);
                }

                if (edit.Payload?.ReceiverId is > 0)
                {
                    receiverIds.Add(edit.Payload.ReceiverId.Value);
                }
            }

            Dictionary<int, string> receiverNames = receiverIds.Count == 0
                ? []
                : await _context.Receivers
                    .AsNoTracking()
                    .Where(receiver => receiverIds.Contains(receiver.Id))
                    .ToDictionaryAsync(receiver => receiver.Id, receiver => receiver.Name ?? $"#{receiver.Id}");

            foreach (var edit in clientEdits)
            {
                clients.TryGetValue(edit.ClientId, out Client? client);
                string? currentReceiver = client?.ReceiverId is int currentId && receiverNames.TryGetValue(currentId, out string? currentName)
                    ? currentName
                    : null;
                int? proposedReceiverId = edit.Payload == null ? client?.ReceiverId : edit.Payload.ReceiverId;
                string? proposedReceiver = proposedReceiverId is int proposedId && receiverNames.TryGetValue(proposedId, out string? proposedName)
                    ? proposedName
                    : null;
                changes[edit.RequestId] = EmployeeApprovalDiff.ChangedOnly(
                    EmployeeApprovalDiff.ForClientEdit(client, edit.Payload, currentReceiver, proposedReceiver));
            }
        }

        if (receiverEdits.Count > 0)
        {
            List<int> receiverIds = receiverEdits.Select(edit => edit.ReceiverId).Distinct().ToList();
            Dictionary<int, Receiver> receivers = await _context.Receivers
                .AsNoTracking()
                .Include(receiver => receiver.Sector)
                .Where(receiver => receiverIds.Contains(receiver.Id) && receiver.NetworkId.HasValue && companyScope.Contains(receiver.NetworkId.Value))
                .ToDictionaryAsync(receiver => receiver.Id);

            HashSet<int> sectorIds = [];
            foreach (var edit in receiverEdits)
            {
                if (receivers.TryGetValue(edit.ReceiverId, out Receiver? receiver) && receiver.SectorId > 0)
                {
                    sectorIds.Add(receiver.SectorId);
                }

                if (edit.Payload?.SectorId > 0)
                {
                    sectorIds.Add(edit.Payload.SectorId);
                }
            }

            Dictionary<int, string> sectorNames = sectorIds.Count == 0
                ? []
                : await _context.Sectors
                    .AsNoTracking()
                    .Where(sector => sectorIds.Contains(sector.Id))
                    .ToDictionaryAsync(sector => sector.Id, sector => sector.Name ?? $"#{sector.Id}");

            foreach (var edit in receiverEdits)
            {
                receivers.TryGetValue(edit.ReceiverId, out Receiver? receiver);
                string? currentSector = receiver?.Sector?.Name
                    ?? (receiver != null && sectorNames.TryGetValue(receiver.SectorId, out string? currentName) ? currentName : null);
                int proposedSectorId = edit.Payload?.SectorId > 0 ? edit.Payload.SectorId : (receiver?.SectorId ?? 0);
                string? proposedSector = proposedSectorId > 0 && sectorNames.TryGetValue(proposedSectorId, out string? proposedName)
                    ? proposedName
                    : null;
                changes[edit.RequestId] = EmployeeApprovalDiff.ChangedOnly(
                    EmployeeApprovalDiff.ForReceiverEdit(receiver, edit.Payload, currentSector, proposedSector));
            }
        }

        return changes;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, string? notes = null)
    {
        ApplicationUser? manager = await _userManager.GetUserAsync(User);
        if (manager == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, manager);
        if (!selectedNetworkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction(nameof(Index));
        }

        Network? selectedNetwork = await _context.Networks
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == selectedNetworkId.Value);
        int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId.Value;
        List<int> companyScope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(_context, companyNetworkId);

        EmployeeApprovalRequestKind? approvedClientKind = null;
        int? approvedClientId = null;

        await using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync();
        try
        {
            NetworkServiceRequest? request = await _context.NetworkServiceRequests
                .FirstOrDefaultAsync(r => r.Id == id && companyScope.Contains(r.NetworkId));
            if (request == null)
            {
                return NotFound();
            }

            if (request.Status != NetworkServiceRequestStatus.Pending)
            {
                TempData["Error"] = "لا يمكن اعتماد طلب غير معلّق.";
                return RedirectToAction(nameof(Index));
            }

            if (string.Equals(request.FeatureKey, FeatureKeys.Sectors, StringComparison.OrdinalIgnoreCase))
            {
                SenderApprovalOutcome senderApproval = await _senderPricingOrchestrator.TryHandlePendingApprovalAsync(request, manager.Id, notes);
                if (!senderApproval.Handled)
                {
                    TempData["Error"] = "تعذر معالجة طلب المرسل الحالي.";
                    return RedirectToAction(nameof(Index));
                }

                if (senderApproval.OutcomeType != SenderApprovalOutcomeType.ApprovedAndCharged)
                {
                    TempData["Error"] = senderApproval.Message;
                    return RedirectToAction(nameof(Index));
                }

                await tx.CommitAsync();
                TempData["Success"] = senderApproval.Message;
                return RedirectToAction(nameof(Index));
            }

            if (!EmployeeApprovalRequestHelper.TryParse(request.Notes, out EmployeeApprovalRequestKind kind, out int entityId, out string? payloadJson))
            {
                TempData["Error"] = "تنسيق الطلب غير معروف.";
                return RedirectToAction(nameof(Index));
            }

            switch (kind)
            {
                case EmployeeApprovalRequestKind.ReceiverCreate:
                    await ApproveReceiverCreateAsync(entityId, companyScope, companyNetworkId, manager.Id);
                    break;
                case EmployeeApprovalRequestKind.ReceiverEdit:
                    await ApproveReceiverEditAsync(entityId, companyScope, payloadJson);
                    break;
                case EmployeeApprovalRequestKind.ClientCreate:
                    await ApproveClientCreateAsync(entityId, companyScope, payloadJson, manager.Id);
                    approvedClientKind = EmployeeApprovalRequestKind.ClientCreate;
                    approvedClientId = entityId;
                    break;
                case EmployeeApprovalRequestKind.ClientEdit:
                    await ApproveClientEditAsync(entityId, companyScope, payloadJson, manager.Id);
                    approvedClientKind = EmployeeApprovalRequestKind.ClientEdit;
                    approvedClientId = entityId;
                    break;
                default:
                    throw new InvalidOperationException("نوع الطلب غير مدعوم.");
            }

            request.Status = NetworkServiceRequestStatus.Approved;
            request.DecidedByUserId = manager.Id;
            request.DecidedAt = DateTime.Now;
            request.Notes = string.IsNullOrWhiteSpace(notes)
                ? request.Notes
                : $"{request.Notes}\nManager note: {notes.Trim()}";

            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            TempData["Success"] = AppMessages.OperationSuccess;
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogWarning(ex, "Failed to approve employee service request #{RequestId}.", id);
            TempData["Error"] = $"تعذر اعتماد الطلب: {ex.Message}";
        }

        if (approvedClientKind == EmployeeApprovalRequestKind.ClientCreate && approvedClientId.HasValue)
        {
            TempData["ResumeWizardClientId"] = approvedClientId.Value.ToString();
            if (TempData["Info"] == null)
            {
                TempData["Info"] =
                    "تم اعتماد المشترك. أكمل إصدار فاتورة التركيب من ملف العميل أو معالج المشترك.";
            }

            return RedirectToAction("Details", "Clients", new { area = "CompanyAdmin", id = approvedClientId.Value });
        }

        if (approvedClientKind == EmployeeApprovalRequestKind.ClientEdit && approvedClientId.HasValue)
        {
            return RedirectToAction("Details", "Clients", new { area = "CompanyAdmin", id = approvedClientId.Value });
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? notes = null)
    {
        ApplicationUser? manager = await _userManager.GetUserAsync(User);
        if (manager == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, manager);
        if (!selectedNetworkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction(nameof(Index));
        }

        Network? selectedNetwork = await _context.Networks
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == selectedNetworkId.Value);
        int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId.Value;
        List<int> companyScope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(_context, companyNetworkId);

        await using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync();
        try
        {
            NetworkServiceRequest? request = await _context.NetworkServiceRequests
                .FirstOrDefaultAsync(r => r.Id == id && companyScope.Contains(r.NetworkId));
            if (request == null)
            {
                return NotFound();
            }

            if (request.Status != NetworkServiceRequestStatus.Pending)
            {
                TempData["Error"] = "لا يمكن رفض طلب غير معلّق.";
                return RedirectToAction(nameof(Index));
            }

            if (string.Equals(request.FeatureKey, FeatureKeys.Sectors, StringComparison.OrdinalIgnoreCase))
            {
                await _senderPricingOrchestrator.TryHandlePendingRejectionAsync(request);
                request.Status = NetworkServiceRequestStatus.Rejected;
                request.DecidedByUserId = manager.Id;
                request.DecidedAt = DateTime.Now;
                request.Notes = string.IsNullOrWhiteSpace(notes)
                    ? request.Notes
                    : $"{request.Notes}\nReject reason: {notes.Trim()}";

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                TempData["Success"] = AppMessages.OperationSuccess;
                return RedirectToAction(nameof(Index));
            }

            if (EmployeeApprovalRequestHelper.TryParse(request.Notes, out EmployeeApprovalRequestKind kind, out int entityId, out _))
            {
                if (kind == EmployeeApprovalRequestKind.ReceiverCreate)
                {
                    Receiver? receiver = await _context.Receivers
                        .FirstOrDefaultAsync(r =>
                            r.Id == entityId &&
                            r.NetworkId.HasValue &&
                            companyScope.Contains(r.NetworkId.Value));
                    if (receiver != null)
                    {
                        _context.Receivers.Remove(receiver);
                    }
                }
                else if (kind == EmployeeApprovalRequestKind.ClientCreate)
                {
                    Client? client = await _context.Clients
                        .FirstOrDefaultAsync(c =>
                            c.Id == entityId &&
                            c.NetworkId.HasValue &&
                            companyScope.Contains(c.NetworkId.Value));
                    if (client != null)
                    {
                        List<SubscriberInstallationInvoice> draftInvoices = await _context.SubscriberInstallationInvoices
                            .Where(i => i.ClientId == client.Id && i.Status == SubscriberInstallationInvoiceStatus.Draft)
                            .ToListAsync();
                        _context.SubscriberInstallationInvoices.RemoveRange(draftInvoices);
                        _context.Clients.Remove(client);
                    }
                }
            }

            request.Status = NetworkServiceRequestStatus.Rejected;
            request.DecidedByUserId = manager.Id;
            request.DecidedAt = DateTime.Now;
            request.Notes = string.IsNullOrWhiteSpace(notes)
                ? request.Notes
                : $"{request.Notes}\nReject reason: {notes.Trim()}";

            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            TempData["Success"] = AppMessages.OperationSuccess;
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogWarning(ex, "Failed to reject employee service request #{RequestId}.", id);
            TempData["Error"] = "تعذر رفض الطلب.";
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task ApproveReceiverCreateAsync(
        int receiverId,
        IReadOnlyCollection<int> companyScope,
        int companyNetworkId,
        string actorUserId)
    {
        Receiver? receiver = await _context.Receivers
            .FirstOrDefaultAsync(r =>
                r.Id == receiverId &&
                r.NetworkId.HasValue &&
                companyScope.Contains(r.NetworkId.Value));
        if (receiver == null)
        {
            throw new InvalidOperationException("تعذر العثور على المستقبل المطلوب.");
        }

        receiver.IsActive = true;

        // خصم سعر إضافة "لاقط/مستقبل" عند اعتماد مدير الشركة للإنشاء.
        await _usageChargeService.ChargeUsageIncreaseAsync(
            companyNetworkId,
            actorUserId,
            PricingChargeUnit.PerReceiver);
    }

    private async Task ApproveReceiverEditAsync(int receiverId, IReadOnlyCollection<int> companyScope, string? payloadJson)
    {
        ReceiverEditApprovalPayload payload = EmployeeApprovalRequestHelper.DeserializePayload<ReceiverEditApprovalPayload>(payloadJson)
            ?? throw new InvalidOperationException("بيانات تعديل المستقبل غير صالحة.");

        Receiver? receiver = await _context.Receivers
            .FirstOrDefaultAsync(r =>
                r.Id == receiverId &&
                r.NetworkId.HasValue &&
                companyScope.Contains(r.NetworkId.Value));
        if (receiver == null)
        {
            throw new InvalidOperationException("تعذر العثور على المستقبل المطلوب.");
        }

        bool sectorValid = await _context.Sectors.AnyAsync(s =>
            s.Id == payload.SectorId &&
            s.NetworkId.HasValue &&
            companyScope.Contains(s.NetworkId.Value) &&
            s.IsActive);
        if (!sectorValid)
        {
            throw new InvalidOperationException("المرسل المحدد للتعديل غير متاح.");
        }

        receiver.Name = payload.Name;
        receiver.SectorId = payload.SectorId;
        receiver.IPAddress = payload.IPAddress;
        receiver.NetworkMask = payload.NetworkMask;
        receiver.Latitude = payload.Latitude;
        receiver.Longitude = payload.Longitude;
        receiver.ElevationMeters = payload.ElevationMeters;
        receiver.AntennaHeightAglMeters = payload.AntennaHeightAglMeters;
        receiver.IsActive = payload.IsActive;
    }
}
