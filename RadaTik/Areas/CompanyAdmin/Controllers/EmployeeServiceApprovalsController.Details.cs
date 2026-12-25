using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services.PricingPolicies;
using global::RadaTik.ViewModels.Approvals;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class EmployeeServiceApprovalsController
{
    [HttpGet]
    public async Task<IActionResult> Details(int id)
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

        NetworkServiceRequest? request = await _context.NetworkServiceRequests
            .AsNoTracking()
            .Include(r => r.Network)
            .Include(r => r.RequestedByUser)
            .FirstOrDefaultAsync(r => r.Id == id && companyScope.Contains(r.NetworkId));

        if (request == null)
        {
            return NotFound();
        }

        bool isSector = string.Equals(request.FeatureKey, FeatureKeys.Sectors, StringComparison.OrdinalIgnoreCase);
        EmployeeApprovalRequestHelper.TryParse(
            request.Notes,
            out EmployeeApprovalRequestKind kind,
            out int entityId,
            out string? payloadJson);

        if (entityId <= 0 && isSector)
        {
            SenderPricingOrchestrator.TryParsePendingSectorMeta(request.Notes, out entityId);
        }

        string actionLabel = kind switch
        {
            EmployeeApprovalRequestKind.ReceiverCreate => "إضافة مستقبل",
            EmployeeApprovalRequestKind.ReceiverEdit => "تعديل مستقبل",
            EmployeeApprovalRequestKind.ClientCreate => "إضافة مشترك",
            EmployeeApprovalRequestKind.ClientEdit => "تعديل مشترك",
            _ when isSector => "إضافة مرسل",
            _ => string.IsNullOrWhiteSpace(request.FeatureKey) ? "طلب موافقة" : request.FeatureKey
        };

        string kindClass = kind switch
        {
            EmployeeApprovalRequestKind.ReceiverCreate => "receiver-create",
            EmployeeApprovalRequestKind.ReceiverEdit => "receiver-edit",
            EmployeeApprovalRequestKind.ClientCreate => "client-create",
            EmployeeApprovalRequestKind.ClientEdit => "client-edit",
            _ when isSector => "sector",
            _ => "unknown"
        };

        string kindIcon = kind switch
        {
            EmployeeApprovalRequestKind.ReceiverCreate => "fas fa-satellite-dish",
            EmployeeApprovalRequestKind.ReceiverEdit => "fas fa-pen-to-square",
            EmployeeApprovalRequestKind.ClientCreate => "fas fa-user-plus",
            EmployeeApprovalRequestKind.ClientEdit => "fas fa-user-pen",
            _ when isSector => "fas fa-broadcast-tower",
            _ => "fas fa-clipboard-check"
        };

        string statusLabel = request.Status switch
        {
            NetworkServiceRequestStatus.Pending => "معلّق",
            NetworkServiceRequestStatus.Approved => "معتمد",
            NetworkServiceRequestStatus.Rejected => "مرفوض",
            NetworkServiceRequestStatus.Cancelled => "ملغى",
            _ => request.Status.ToString()
        };

        List<ApprovalFactRow> requestFacts =
        [
            new() { Label = "رقم الطلب", Value = $"#{request.Id}" },
            new() { Label = "نوع الإجراء", Value = actionLabel },
            new() { Label = "الحالة", Value = statusLabel },
            new()
            {
                Label = "الحسم المتوقع",
                Value = request.AmountSYP > 0m
                    ? $"{SyrianCurrencyHelper.FormatNew(request.AmountSYP)} ل.س.ج"
                    : "لا يوجد"
            },
            new() { Label = "تاريخ الطلب", Value = request.RequestedAt.ToString("yyyy/MM/dd HH:mm") },
            new()
            {
                Label = "الموظف",
                Value = request.RequestedByUser?.FullName
                    ?? request.RequestedByUser?.UserName
                    ?? request.RequestedByUserId
            }
        ];

        if (request.DecidedAt.HasValue)
        {
            requestFacts.Add(new ApprovalFactRow
            {
                Label = "تاريخ القرار",
                Value = request.DecidedAt.Value.ToString("yyyy/MM/dd HH:mm")
            });
        }

        List<ApprovalFactRow> clientFacts = [];
        List<ApprovalFactRow> receiverFacts = [];
        List<ApprovalFactRow> sectorFacts = [];
        string? clientDetailsUrl = null;
        string? receiverDetailsUrl = null;
        string? sectorDetailsUrl = null;

        if (kind is EmployeeApprovalRequestKind.ClientCreate or EmployeeApprovalRequestKind.ClientEdit && entityId > 0)
        {
            ClientApprovalPayload? payload =
                EmployeeApprovalRequestHelper.DeserializePayload<ClientApprovalPayload>(payloadJson);

            Client? client = await _context.Clients
                .AsNoTracking()
                .FirstOrDefaultAsync(c =>
                    c.Id == entityId &&
                    c.NetworkId.HasValue &&
                    companyScope.Contains(c.NetworkId.Value));

            if (kind == EmployeeApprovalRequestKind.ClientEdit && request.Status == NetworkServiceRequestStatus.Pending)
            {
                int? proposedReceiverId = payload == null ? client?.ReceiverId : payload.ReceiverId;
                string? currentReceiverName = await ReceiverNameAsync(client?.ReceiverId);
                string? proposedReceiverName = await ReceiverNameAsync(proposedReceiverId);
                clientFacts.AddRange(EmployeeApprovalDiff.ForClientEdit(
                    client,
                    payload,
                    currentReceiverName,
                    proposedReceiverName));
                clientFacts.Add(Fact("اسم المستخدم", client?.UserName));
                clientFacts.Add(Fact("الباقة", client?.ProfileName));
                clientFacts.Add(Fact("حالة الاتصال", client?.ConnectionStatus));
                clientFacts.Add(Fact("مفعّل", client == null ? null : (client.IsActive ? "نعم" : "لا")));
                clientFacts.RemoveAll(f => !f.IsChanged && string.IsNullOrWhiteSpace(f.Value));
            }
            else
            {
                string? receiverName = null;
                if ((payload?.ReceiverId ?? client?.ReceiverId) is int rid && rid > 0)
                {
                    receiverName = await ReceiverNameAsync(rid);
                }

                List<ApprovalFactRow> clientRows =
                [
                    Fact("الاسم", payload?.Name ?? client?.Name),
                    Fact("اسم المستخدم", payload?.UserName ?? client?.UserName),
                    Fact("SID", payload?.SID ?? client?.SID),
                    Fact("الهاتف", payload?.PhoneNumber ?? client?.PhoneNumber),
                    Fact("الباقة", payload?.ProfileName ?? client?.ProfileName),
                    Fact("العنوان", payload?.ResidenceAddress ?? client?.ResidenceAddress),
                    Fact("المهنة", payload?.Occupation ?? client?.Occupation),
                    Fact("مكان العمل", payload?.Workplace ?? client?.Workplace),
                    Fact("مصدر الكهرباء الرئيسي", payload?.PowerSource ?? client?.PowerSource),
                    Fact("مصدر الكهرباء الفرعي", payload?.SecondaryPowerSource ?? client?.SecondaryPowerSource),
                    Fact("البناء", payload?.Building ?? client?.Building),
                    Fact("الطابق", payload?.Floor ?? client?.Floor),
                    Fact("الشقة", payload?.Apartment ?? client?.Apartment),
                    Fact("اللاقط", receiverName ?? ((payload?.ReceiverId ?? client?.ReceiverId)?.ToString())),
                    Fact("VIP", (payload?.IsVip ?? client?.IsVip) == true ? "نعم" : "لا"),
                    Fact("حالة الاتصال", client?.ConnectionStatus),
                    Fact("مفعّل", (client?.IsActive == true) ? "نعم" : "لا")
                ];
                clientFacts.AddRange(clientRows.Where(f => !string.IsNullOrWhiteSpace(f.Value)));
            }

            clientDetailsUrl = Url.Action("Details", "Clients", new { area = "CompanyAdmin", id = entityId });
        }
        else if (kind is EmployeeApprovalRequestKind.ReceiverCreate or EmployeeApprovalRequestKind.ReceiverEdit && entityId > 0)
        {
            ReceiverEditApprovalPayload? payload =
                EmployeeApprovalRequestHelper.DeserializePayload<ReceiverEditApprovalPayload>(payloadJson);

            Receiver? receiver = await _context.Receivers
                .AsNoTracking()
                .Include(r => r.Sector)
                .FirstOrDefaultAsync(r =>
                    r.Id == entityId &&
                    r.NetworkId.HasValue &&
                    companyScope.Contains(r.NetworkId.Value));

            int sectorId = payload?.SectorId > 0 ? payload.SectorId : (receiver?.SectorId ?? 0);
            string? sectorName = receiver?.Sector?.Name;
            if (string.IsNullOrWhiteSpace(sectorName) && (receiver?.SectorId ?? 0) > 0)
            {
                sectorName = await SectorNameAsync(receiver!.SectorId);
            }

            if (kind == EmployeeApprovalRequestKind.ReceiverEdit && request.Status == NetworkServiceRequestStatus.Pending)
            {
                int proposedSectorId = payload == null ? (receiver?.SectorId ?? 0) : payload.SectorId;
                string? proposedSectorName = proposedSectorId == receiver?.SectorId
                    ? sectorName
                    : await SectorNameAsync(proposedSectorId);
                receiverFacts.AddRange(EmployeeApprovalDiff.ForReceiverEdit(
                    receiver,
                    payload,
                    sectorName,
                    proposedSectorName));
            }
            else
            {
                if (string.IsNullOrWhiteSpace(sectorName) && sectorId > 0)
                {
                    sectorName = await SectorNameAsync(sectorId);
                }

                List<ApprovalFactRow> receiverRows =
                [
                    Fact("الاسم", payload?.Name ?? receiver?.Name),
                    Fact("عنوان IP", payload?.IPAddress ?? receiver?.IPAddress),
                    Fact("قناع الشبكة", payload?.NetworkMask ?? receiver?.NetworkMask),
                    Fact("المرسل", sectorName ?? (sectorId > 0 ? $"#{sectorId}" : null)),
                    Fact(
                        "الإحداثيات",
                        FormatCoords(
                            payload?.Latitude ?? receiver?.Latitude,
                            payload?.Longitude ?? receiver?.Longitude)),
                    Fact(
                        "الارتفاع (م)",
                        (payload?.ElevationMeters ?? receiver?.ElevationMeters)?.ToString("0.##")),
                    Fact(
                        "ارتفاع الهوائي (م)",
                        (payload?.AntennaHeightAglMeters ?? receiver?.AntennaHeightAglMeters)?.ToString("0.##")),
                    Fact("مفعّل", (payload?.IsActive ?? receiver?.IsActive) == true ? "نعم" : "لا")
                ];
                receiverFacts.AddRange(receiverRows.Where(f => !string.IsNullOrWhiteSpace(f.Value)));
            }

            receiverDetailsUrl = Url.Action("Details", "Receiver", new { area = "CompanyAdmin", id = entityId });
            if (sectorId > 0)
            {
                sectorDetailsUrl = Url.Action("Details", "Sector", new { area = "CompanyAdmin", id = sectorId });
            }
        }
        else if (isSector && entityId > 0)
        {
            Sector? sector = await _context.Sectors
                .AsNoTracking()
                .FirstOrDefaultAsync(s =>
                    s.Id == entityId &&
                    s.NetworkId.HasValue &&
                    companyScope.Contains(s.NetworkId.Value));

            if (sector != null)
            {
                List<ApprovalFactRow> sectorRows =
                [
                    Fact("الاسم", sector.Name),
                    Fact("عنوان IP", sector.IPAddress),
                    Fact("الاتجاه", $"{sector.Direction:0.##}°"),
                    Fact("زاوية الانتشار", $"{sector.CoverageAngle:0.##}°"),
                    Fact("مدى الانتشار", $"{sector.CoverageRange:0.##} كم"),
                    Fact("الإحداثيات", FormatCoords(sector.Latitude, sector.Longitude)),
                    Fact("الارتفاع (م)", sector.ElevationMeters?.ToString("0.##")),
                    Fact("ارتفاع الهوائي (م)", sector.AntennaHeightAglMeters?.ToString("0.##")),
                    Fact("مفعّل", sector.IsActive ? "نعم" : "لا")
                ];
                sectorFacts.AddRange(sectorRows.Where(f => !string.IsNullOrWhiteSpace(f.Value)));

                sectorDetailsUrl = Url.Action("Details", "Sector", new { area = "CompanyAdmin", id = entityId });
            }
        }

        EmployeeApprovalDetailsViewModel model = new()
        {
            RequestId = request.Id,
            ActionLabel = actionLabel,
            KindClass = kindClass,
            KindIcon = kindIcon,
            Kind = kind,
            IsSector = isSector,
            IsPending = request.Status == NetworkServiceRequestStatus.Pending,
            StatusLabel = statusLabel,
            EmployeeName = request.RequestedByUser?.FullName
                ?? request.RequestedByUser?.UserName
                ?? request.RequestedByUserId,
            RequestedAt = request.RequestedAt,
            AmountSyp = request.AmountSYP,
            NetworkName = request.Network?.Name ?? $"#{request.NetworkId}",
            EntityId = entityId,
            RequestFacts = requestFacts,
            ClientFacts = clientFacts,
            ReceiverFacts = receiverFacts,
            SectorFacts = sectorFacts,
            ClientDetailsUrl = clientDetailsUrl,
            ReceiverDetailsUrl = receiverDetailsUrl,
            SectorDetailsUrl = sectorDetailsUrl
        };

        return View(model);
    }

    private async Task<string?> ReceiverNameAsync(int? receiverId)
    {
        if (receiverId is not > 0)
        {
            return null;
        }

        return await _context.Receivers
            .AsNoTracking()
            .Where(r => r.Id == receiverId.Value)
            .Select(r => r.Name)
            .FirstOrDefaultAsync();
    }

    private async Task<string?> SectorNameAsync(int sectorId)
    {
        if (sectorId <= 0)
        {
            return null;
        }

        return await _context.Sectors
            .AsNoTracking()
            .Where(s => s.Id == sectorId)
            .Select(s => s.Name)
            .FirstOrDefaultAsync();
    }

    private static ApprovalFactRow Fact(string label, string? value) =>
        new() { Label = label, Value = value?.Trim() ?? string.Empty };

    private static string? FormatCoords(double? lat, double? lng)
    {
        if (!lat.HasValue || !lng.HasValue)
        {
            return null;
        }

        if (lat.Value == 0d && lng.Value == 0d)
        {
            return null;
        }

        return $"{lat.Value:0.######}, {lng.Value:0.######}";
    }
}
