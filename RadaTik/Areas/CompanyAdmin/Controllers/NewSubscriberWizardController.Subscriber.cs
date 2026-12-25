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

public partial class NewSubscriberWizardController
{

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Subscriber(NewSubscriberWizardSubscriberFormModel model)
    {
        NewSubscriberWizardState? state = HttpContext.Session.GetWizardState();
        if (state == null)
        {
            return WizardRedirect(nameof(Start));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return WizardRedirect(nameof(Start));
        }

        model.Path = state.Path;
        if (state.Path != NewSubscriberWizardPath.TowerDirect)
        {
            model.ReceiverId = state.ReceiverId ?? model.ReceiverId;
        }

        model.MikroTikServerId = state.MikroTikServerId ?? model.MikroTikServerId;

        if (state.Path == NewSubscriberWizardPath.TowerDirect && !model.MikroTikServerId.HasValue)
        {
            ModelState.AddModelError(nameof(model.MikroTikServerId), "خادم MikroTik مطلوب عند الاتصال من البرج مباشرة.");
        }

        if (!model.MikroTikServerId.HasValue)
        {
            ModelState.AddModelError(nameof(model.ProfileId), "اختر خادم MikroTik أولاً لعرض بروفايلاته.");
        }
        else if (model.ProfileId is not > 0)
        {
            ModelState.AddModelError(nameof(model.ProfileId), "البروفايل مطلوب.");
        }
        else
        {
            bool profileBelongsToSelectedServer = await _formLookup.ProfileBelongsToServerAsync(
                model.ProfileId.Value,
                model.MikroTikServerId.Value,
                networkId.Value);
            if (!profileBelongsToSelectedServer)
            {
                ModelState.AddModelError(nameof(model.ProfileId), "البروفايل المحدد لا يتبع خادم MikroTik المختار.");
            }
        }

        ValidateNationalIdImage(model.NationalIdFront, nameof(model.NationalIdFront));
        ValidateNationalIdImage(model.NationalIdBack, nameof(model.NationalIdBack));

        if (!ModelState.IsValid)
        {
            await LoadSubscriberViewDataAsync(networkId.Value, state, model.MikroTikServerId);
            ViewData["Title"] = "بيانات المشترك الجديد";
            return WizardView("Subscriber", model);
        }

        Client client = new()
        {
            Name = model.Name,
            SID = model.SID,
            UserName = model.UserName,
            Password = model.Password,
            ProfileId = model.ProfileId!.Value,
            PhoneNumber = model.PhoneNumber,
            ResidenceAddress = model.ResidenceAddress,
            Occupation = string.IsNullOrWhiteSpace(model.Occupation) ? null : model.Occupation.Trim(),
            Workplace = string.IsNullOrWhiteSpace(model.Workplace) ? null : model.Workplace.Trim(),
            TelegramChatId = string.IsNullOrWhiteSpace(model.TelegramChatId) ? null : model.TelegramChatId.Trim(),
            Building = string.IsNullOrWhiteSpace(model.Building) ? null : model.Building.Trim(),
            Floor = string.IsNullOrWhiteSpace(model.Floor) ? null : model.Floor.Trim(),
            PowerSource = string.IsNullOrWhiteSpace(model.PowerSource) ? null : model.PowerSource.Trim(),
            Latitude = model.Latitude,
            Longitude = model.Longitude,
            Service = string.IsNullOrWhiteSpace(model.Service) ? null : model.Service.Trim(),
            Address = string.IsNullOrWhiteSpace(model.Address) ? null : model.Address.Trim(),
            AccountCurrency = model.AccountCurrency,
            ReceiverId = state.Path == NewSubscriberWizardPath.TowerDirect ? null : model.ReceiverId,
            MikroTikServerId = model.MikroTikServerId,
            IsActive = model.IsActive,
            IsVip = model.IsVip,
            VipNote = model.VipNote,
            VipBenefitKind = model.IsVip ? model.VipBenefitKind : ClientVipBenefitKind.None,
            VipDiscountPercent = model.IsVip && model.VipBenefitKind == ClientVipBenefitKind.Discount
                ? model.VipDiscountPercent
                : 0m,
            ServiceStartDate = model.ServiceStartDate,
            AccountExpirationDate = model.AccountExpirationDate
        };

        NewSubscriberWizardOrchestrator.CreateSubscriberResult result = await _orchestrator.CreateSubscriberAsync(
            client,
            user,
            networkId.Value,
            state.Path,
            model.DbUserName,
            model.DbPassword,
            model.AcknowledgeOtherCompanyPhone);

        if (!result.Success)
        {
            TempData["Error"] = result.ErrorMessage;
            await LoadSubscriberViewDataAsync(networkId.Value, state, model.MikroTikServerId);
            ViewData["Title"] = "بيانات المشترك الجديد";
            return WizardView("Subscriber", model);
        }

        state.ClientId = result.ClientId;
        state.InvoiceId = result.InvoiceId;
        if (model.MikroTikServerId.HasValue)
        {
            state.MikroTikServerId = model.MikroTikServerId;
        }

        string? imageWarning = null;
        if (result.ClientId is int createdClientId)
        {
            imageWarning = await SaveWizardNationalIdImagesAsync(
                createdClientId,
                model.NationalIdFront,
                model.NationalIdBack);
        }

        HttpContext.Session.SetWizardState(state);

        if (!string.IsNullOrWhiteSpace(result.MikroTikWarning))
        {
            TempData["Info"] = CombineMessages(result.MikroTikWarning, imageWarning);
        }
        else
        {
            string successMessage = result.RequiresManagerApproval
                ? "تم تسجيل المشترك كطلب موافقة لمدير الشركة. بعد الاعتماد يُنشأ الحساب على سيرفر MikroTik مباشرة."
                : "تم إنشاء المشترك. حدّد كميات المواد لإصدار الفاتورة.";
            if (!string.IsNullOrWhiteSpace(imageWarning))
            {
                TempData["Info"] = CombineMessages(successMessage, imageWarning);
            }
            else
            {
                TempData[result.RequiresManagerApproval ? "Info" : "Success"] = successMessage;
            }
        }

        return WizardRedirect(nameof(Invoice));
    }

    [HttpGet]
    public async Task<IActionResult> Invoice()
    {
        NewSubscriberWizardState? state = HttpContext.Session.GetWizardState();
        if (state?.InvoiceId == null)
        {
            return WizardRedirect(nameof(Start));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return WizardRedirect(nameof(Start));
        }

        SubscriberInstallationInvoice? invoice = await _context.SubscriberInstallationInvoices
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == state.InvoiceId && i.NetworkId == networkId.Value);
        if (invoice == null)
        {
            return NotFound();
        }

        bool requiresApproval = state.ClientId.HasValue && await _context.Clients
            .AsNoTracking()
            .AnyAsync(c => c.Id == state.ClientId && c.ConnectionStatus == EmployeeApprovalStates.PendingClientConnectionStatus);

        PricingWarehouseReadiness warehouseReadiness = await _warehouseLinkService.GetReadinessAsync(networkId.Value);

        List<NewSubscriberWizardInvoiceLineViewModel> lines = [];
        foreach (SubscriberInstallationInvoiceItem item in invoice.Items)
        {
            IReadOnlyList<WarehouseModelOption> models = [];
            if (item.IsStockItem && !string.IsNullOrWhiteSpace(item.MaterialKey))
            {
                models = await _warehouseLinkService.GetModelsForMaterialAsync(
                    networkId.Value, item.MaterialKey);
            }

            lines.Add(new NewSubscriberWizardInvoiceLineViewModel
            {
                ItemId = item.Id,
                ItemName = item.ItemName,
                MaterialKey = item.MaterialKey,
                IsStockItem = item.IsStockItem,
                WarehouseItemId = item.WarehouseItemId,
                AvailableModels = models.Select(m => new InvoiceWarehouseModelOptionViewModel
                {
                    WarehouseItemId = m.WarehouseItemId,
                    DisplayLabel = m.DisplayLabel,
                    IsDefault = m.IsDefault
                }).ToList(),
                UnitPrice = item.UnitPrice,
                Quantity = item.Quantity,
                LineTotal = item.LineTotal
            });
        }

        NewSubscriberWizardInvoiceViewModel vm = new()
        {
            InvoiceId = invoice.Id,
            ClientId = invoice.ClientId,
            ClientName = invoice.ClientName,
            Path = state.Path,
            RequiresManagerApproval = requiresApproval,
            WarehousePricingReady = warehouseReadiness.IsReadyForWarehouseFinalize,
            UnlinkedStockLineCount = warehouseReadiness.UnlinkedStockLineCount,
            TotalAmount = invoice.TotalAmount,
            Lines = lines
        };

        ViewData["Title"] = "فاتورة تجهيز المشترك";
        return WizardView("Invoice", vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Invoice(int invoiceId, List<NewSubscriberWizardInvoiceLineViewModel> lines, bool finalize)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue || user == null)
        {
            return WizardRedirect(nameof(Start));
        }

        IReadOnlyList<DraftInvoiceLineUpdate> updates = lines
            .Select(l => new DraftInvoiceLineUpdate
            {
                ItemId = l.ItemId,
                Quantity = l.Quantity,
                WarehouseItemId = l.WarehouseItemId
            })
            .ToList();

        FinalizeInvoiceResult updateResult = await _invoiceService.UpdateDraftInvoiceItemsAsync(
            invoiceId, networkId.Value, updates);
        if (!updateResult.Success)
        {
            TempData["Error"] = updateResult.ErrorMessage;
            return WizardRedirect(nameof(Invoice));
        }

        if (finalize)
        {
            PricingWarehouseReadiness readinessCheck = await _warehouseLinkService.GetReadinessAsync(networkId.Value);
            if (!readinessCheck.IsReadyForWarehouseFinalize)
            {
                TempData["Error"] = "أكمل ربط مواد التركيب بأصناف المستودع من صفحة تسعير التركيب قبل الإصدار.";
                return WizardRedirect(nameof(Invoice));
            }

            NewSubscriberWizardState? state = HttpContext.Session.GetWizardState();
            bool requiresApproval = state?.ClientId is int clientId && await _context.Clients
                .AsNoTracking()
                .AnyAsync(c => c.Id == clientId && c.ConnectionStatus == EmployeeApprovalStates.PendingClientConnectionStatus);
            if (requiresApproval)
            {
                TempData["Error"] = "لا يمكن إصدار الفاتورة وخصم المستودع قبل موافقة المدير على المشترك.";
                return WizardRedirect(nameof(Invoice));
            }

            FinalizeInvoiceResult finalizeResult = await _invoiceService.FinalizeInvoiceAsync(
                invoiceId, networkId.Value, user.Id);
            if (!finalizeResult.Success)
            {
                TempData["Error"] = finalizeResult.ErrorMessage;
                return WizardRedirect(nameof(Invoice));
            }

            if (state != null)
            {
                state.InvoiceId = invoiceId;
                HttpContext.Session.SetWizardState(state);
            }

            return WizardRedirect(nameof(CollectPayment), new { id = invoiceId });
        }

        TempData["Success"] = "تم حفظ الكميات.";
        return WizardRedirect(nameof(Invoice));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CollectPayment(
        int invoiceId,
        decimal amount,
        SubscriberInstallationPaymentMethod paymentMethod,
        string? notes)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue || user == null)
        {
            return WizardRedirect(nameof(Start));
        }

        RegisterInstallationPaymentResult result = await _invoiceService.RegisterPaymentAsync(
            invoiceId, networkId.Value, user.Id, amount, paymentMethod, notes);
        if (!result.Success)
        {
            TempData["Error"] = result.ErrorMessage;
            return WizardRedirect(nameof(CollectPayment), new { id = invoiceId });
        }

        TempData["Success"] = result.NewStatus == SubscriberInstallationInvoiceStatus.Paid
            ? "تم تسديد الفاتورة بالكامل."
            : "تم تسجيل الدفعة.";
        return WizardRedirect(nameof(Complete), new { invoiceId, paymentRecorded = true });
    }

    [HttpGet]
    public async Task<IActionResult> Complete(int invoiceId, bool paymentRecorded = false)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return WizardRedirect(nameof(Start));
        }

        SubscriberInstallationInvoice? invoice = await _context.SubscriberInstallationInvoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.NetworkId == networkId.Value);
        if (invoice == null)
        {
            return NotFound();
        }

        bool requiresApproval = await _context.Clients
            .AsNoTracking()
            .AnyAsync(c => c.Id == invoice.ClientId && c.ConnectionStatus == EmployeeApprovalStates.PendingClientConnectionStatus);

        HttpContext.Session.ClearWizardState();

        NewSubscriberWizardCompleteViewModel vm = new()
        {
            ClientId = invoice.ClientId,
            InvoiceId = invoice.Id,
            ClientName = invoice.ClientName,
            RequiresManagerApproval = requiresApproval,
            InvoiceFinalized = invoice.Status is SubscriberInstallationInvoiceStatus.Finalized
                or SubscriberInstallationInvoiceStatus.Paid
                or SubscriberInstallationInvoiceStatus.PartiallyPaid,
            PaymentRecorded = paymentRecorded || invoice.Status == SubscriberInstallationInvoiceStatus.Paid
        };
        ViewData["Title"] = "اكتمال إضافة المشترك";
        return WizardView("Complete", vm);
    }

    [HttpGet]
    public IActionResult Cancel()
    {
        HttpContext.Session.ClearWizardState();
        return RedirectToAction("Index", "Clients", new { area = CurrentArea });
    }

    [HttpGet]
    public async Task<IActionResult> SearchSharedReceivers(int? serverId, int? sectorId)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(Array.Empty<object>());
        }

        IQueryable<Receiver> query = SharedReceiverQuery(networkId.Value, serverId, sectorId);

        List<WizardSharedReceiverOptionJson> rows = await query
            .OrderBy(r => r.Name)
            .Select(r => new WizardSharedReceiverOptionJson(
                r.Id,
                r.Name ?? ("#" + r.Id),
                r.Sector.Name ?? "—",
                r.Sector.MikroTikServer != null ? r.Sector.MikroTikServer.Name : "—"))
            .Take(200)
            .ToListAsync();

        return Json(rows);
    }

    private void ValidateNationalIdImage(IFormFile? file, string fieldName)
    {
        if (file == null || file.Length <= 0)
        {
            return;
        }

        if (ImageUploadRules.IsNationalIdTooLarge(file))
        {
            ModelState.AddModelError(fieldName, ImageUploadRules.MaxNationalIdImageSizeMessage);
        }
    }

    private async Task<string?> SaveWizardNationalIdImagesAsync(
        int clientId,
        IFormFile? front,
        IFormFile? back)
    {
        if ((front == null || front.Length <= 0) && (back == null || back.Length <= 0))
        {
            return null;
        }

        Client? client = await _context.Clients.FirstOrDefaultAsync(c => c.Id == clientId);
        if (client == null)
        {
            return "تم إنشاء المشترك، لكن تعذر حفظ صور الهوية.";
        }

        List<string> errors = [];
        if (front != null && front.Length > 0)
        {
            var saved = await _nationalIdImages.SaveAsync(clientId, front);
            if (saved.IsSuccess && !string.IsNullOrWhiteSpace(saved.Value))
            {
                client.NationalIdFrontPath = saved.Value;
            }
            else
            {
                errors.Add(saved.ErrorMessage ?? "تعذر حفظ الوجه الأمامي للهوية.");
            }
        }

        if (back != null && back.Length > 0)
        {
            var saved = await _nationalIdImages.SaveAsync(clientId, back);
            if (saved.IsSuccess && !string.IsNullOrWhiteSpace(saved.Value))
            {
                client.NationalIdBackPath = saved.Value;
            }
            else
            {
                errors.Add(saved.ErrorMessage ?? "تعذر حفظ الوجه الخلفي للهوية.");
            }
        }

        if (client.NationalIdFrontPath != null || client.NationalIdBackPath != null)
        {
            client.LastUpdated = DateTime.Now;
            await _context.SaveChangesAsync();
        }

        return errors.Count == 0
            ? null
            : "تم إنشاء المشترك، لكن تعذر حفظ بعض صور الهوية: " + string.Join(" ", errors);
    }

    private static string CombineMessages(string primary, string? extra) =>
        string.IsNullOrWhiteSpace(extra) ? primary : primary + " " + extra;
}
