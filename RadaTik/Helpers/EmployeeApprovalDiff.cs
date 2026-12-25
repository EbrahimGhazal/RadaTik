using System.Globalization;
using RadaTik.Models;
using RadaTik.ViewModels.Approvals;

namespace RadaTik.Helpers;

/// <summary>
/// يقارن قيمة السجل الحالية بما سيُطبَّق عند اعتماد طلب التعديل.
/// الحقول التي يتجاهلها الاعتماد لا تُعلَّم كمعدّلة.
/// </summary>
public static class EmployeeApprovalDiff
{
    public const string EmptyDisplay = "—";

    public static IReadOnlyList<ApprovalFactRow> ForClientEdit(
        Client? current,
        ClientApprovalPayload? payload,
        string? currentReceiverName,
        string? proposedReceiverName)
    {
        if (current == null && payload == null)
        {
            return [];
        }

        string? proposedName = payload?.Name ?? current?.Name;
        string? proposedSid = !string.IsNullOrWhiteSpace(payload?.SID) ? payload!.SID.Trim() : current?.SID;
        string? proposedPhone = payload?.PhoneNumber ?? current?.PhoneNumber;
        string? proposedAddress = payload == null ? current?.ResidenceAddress : payload.ResidenceAddress;
        string? proposedOccupation = payload == null ? current?.Occupation : payload.Occupation;
        string? proposedWorkplace = payload == null ? current?.Workplace : payload.Workplace;
        string? proposedPower = payload == null ? current?.PowerSource : payload.PowerSource;
        string? proposedSecondaryPower = payload == null ? current?.SecondaryPowerSource : payload.SecondaryPowerSource;
        string? proposedBuilding = payload == null ? current?.Building : payload.Building;
        string? proposedFloor = payload == null ? current?.Floor : payload.Floor;
        string? proposedApartment = payload == null ? current?.Apartment : payload.Apartment;
        int? proposedReceiverId = payload == null ? current?.ReceiverId : payload.ReceiverId;
        bool proposedVip = payload?.IsVip ?? current?.IsVip ?? false;
        string? proposedVipNote = payload == null
            ? current?.VipNote
            : (proposedVip ? payload.VipNote : null);
        double? proposedLat = payload == null ? current?.Latitude : payload.Latitude;
        double? proposedLng = payload == null ? current?.Longitude : payload.Longitude;

        List<ApprovalFactRow> rows =
        [
            Compare("الاسم", current?.Name, proposedName),
            Compare("SID", current?.SID, proposedSid),
            Compare("الهاتف", current?.PhoneNumber, proposedPhone),
            Compare("العنوان", current?.ResidenceAddress, proposedAddress),
            Compare("المهنة", current?.Occupation, proposedOccupation),
            Compare("مكان العمل", current?.Workplace, proposedWorkplace),
            Compare("مصدر الكهرباء الرئيسي", current?.PowerSource, proposedPower),
            Compare("مصدر الكهرباء الفرعي", current?.SecondaryPowerSource, proposedSecondaryPower),
            Compare("البناء", current?.Building, proposedBuilding),
            Compare("الطابق", current?.Floor, proposedFloor),
            Compare("الشقة", current?.Apartment, proposedApartment),
            Compare(
                "اللاقط",
                ReceiverLabel(current?.ReceiverId, currentReceiverName),
                ReceiverLabel(proposedReceiverId, proposedReceiverName)),
            Compare("VIP", YesNo(current?.IsVip == true), YesNo(proposedVip)),
            Compare("ملاحظة VIP", current?.IsVip == true ? current.VipNote : null, proposedVip ? proposedVipNote : null),
            Compare("الإحداثيات", FormatCoords(current?.Latitude, current?.Longitude), FormatCoords(proposedLat, proposedLng))
        ];

        return rows.Where(KeepVisible).ToList();
    }

    public static IReadOnlyList<ApprovalFactRow> ForReceiverEdit(
        Receiver? current,
        ReceiverEditApprovalPayload? payload,
        string? currentSectorName,
        string? proposedSectorName)
    {
        if (current == null && payload == null)
        {
            return [];
        }

        int proposedSectorId = payload == null ? (current?.SectorId ?? 0) : payload.SectorId;
        List<ApprovalFactRow> rows =
        [
            Compare("الاسم", current?.Name, payload == null ? current?.Name : payload.Name),
            Compare("عنوان IP", current?.IPAddress, payload == null ? current?.IPAddress : payload.IPAddress),
            Compare("قناع الشبكة", current?.NetworkMask, payload == null ? current?.NetworkMask : payload.NetworkMask),
            Compare(
                "المرسل",
                SectorLabel(current?.SectorId, currentSectorName),
                SectorLabel(proposedSectorId, proposedSectorName)),
            Compare(
                "الإحداثيات",
                FormatCoords(current?.Latitude, current?.Longitude),
                FormatCoords(
                    payload == null ? current?.Latitude : payload.Latitude,
                    payload == null ? current?.Longitude : payload.Longitude)),
            Compare(
                "الارتفاع (م)",
                FormatNumber(current?.ElevationMeters),
                FormatNumber(payload == null ? current?.ElevationMeters : payload.ElevationMeters)),
            Compare(
                "ارتفاع الهوائي (م)",
                FormatNumber(current?.AntennaHeightAglMeters),
                FormatNumber(payload == null ? current?.AntennaHeightAglMeters : payload.AntennaHeightAglMeters)),
            Compare(
                "مفعّل",
                YesNo(current?.IsActive == true),
                YesNo(payload == null ? current?.IsActive == true : payload.IsActive))
        ];

        return rows.Where(KeepVisible).ToList();
    }

    public static IReadOnlyList<ApprovalFactRow> ChangedOnly(IEnumerable<ApprovalFactRow> rows) =>
        rows.Where(row => row.IsChanged).ToList();

    private static bool KeepVisible(ApprovalFactRow row) =>
        row.IsChanged
        || (!string.IsNullOrWhiteSpace(row.Value) && row.Value != EmptyDisplay);

    private static ApprovalFactRow Compare(string label, string? previous, string? proposed)
    {
        string before = Display(previous);
        string after = Display(proposed);
        bool changed = !string.Equals(Normalize(previous), Normalize(proposed), StringComparison.Ordinal);
        return new ApprovalFactRow
        {
            Label = label,
            Value = after,
            PreviousValue = changed ? before : null,
            IsChanged = changed
        };
    }

    private static string Display(string? value)
    {
        string normalized = Normalize(value);
        return normalized.Length == 0 ? EmptyDisplay : normalized;
    }

    private static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();

    private static string YesNo(bool value) => value ? "نعم" : "لا";

    private static string? FormatNumber(double? value) =>
        value?.ToString("0.##", CultureInfo.InvariantCulture);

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

        return string.Create(CultureInfo.InvariantCulture, $"{lat.Value:0.######}, {lng.Value:0.######}");
    }

    private static string? ReceiverLabel(int? receiverId, string? receiverName)
    {
        if (!string.IsNullOrWhiteSpace(receiverName))
        {
            return receiverName.Trim();
        }

        return receiverId is > 0 ? $"#{receiverId.Value}" : null;
    }

    private static string? SectorLabel(int? sectorId, string? sectorName)
    {
        if (!string.IsNullOrWhiteSpace(sectorName))
        {
            return sectorName.Trim();
        }

        return sectorId is > 0 ? $"#{sectorId.Value}" : null;
    }
}
