using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.ViewModels.Approvals;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class EmployeeApprovalDiffTests
{
    [Fact]
    public void ForClientEdit_MarksAddressAndFloor_AndIgnoresUnappliedProfileId()
    {
        Client current = new()
        {
            Name = "وائل سلوم",
            SID = "04010070756",
            PhoneNumber = "0991888174",
            ResidenceAddress = "اللاذقية",
            Occupation = "مهندس",
            Workplace = "شركة",
            Building = "12",
            Floor = "الثالث",
            IsVip = false,
            ProfileId = 4,
            ProfileName = "10M"
        };
        ClientApprovalPayload payload = new()
        {
            Name = "وائل سلوم",
            SID = "04010070756",
            PhoneNumber = "0991888174",
            ResidenceAddress = "اللاذقية - مشروع الزراعة",
            Occupation = "مهندس",
            Workplace = "شركة",
            Building = "12",
            Floor = "الرابع",
            ProfileId = 9,
            ProfileName = "20M",
            IsVip = false
        };

        IReadOnlyList<ApprovalFactRow> rows = EmployeeApprovalDiff.ForClientEdit(current, payload, null, null);
        IReadOnlyList<ApprovalFactRow> changed = EmployeeApprovalDiff.ChangedOnly(rows);

        Assert.Equal(2, changed.Count);
        Assert.Contains(changed, row => row.Label == "العنوان" && row.PreviousValue == "اللاذقية" && row.Value == "اللاذقية - مشروع الزراعة");
        Assert.Contains(changed, row => row.Label == "الطابق" && row.PreviousValue == "الثالث" && row.Value == "الرابع");
        Assert.DoesNotContain(rows, row => row.Label.Contains("باقة", StringComparison.Ordinal));
        Assert.DoesNotContain(changed, row => row.Label == "الاسم");
    }

    [Fact]
    public void ForClientEdit_EmptySidKeepsCurrent_AndOmittedAddressClearsIt()
    {
        Client current = new()
        {
            Name = "سامر",
            SID = "111",
            ResidenceAddress = "طرطوس",
            SecondaryPowerSource = "طاقة شمسية"
        };
        ClientApprovalPayload payload = new()
        {
            Name = "سامر",
            SID = " ",
            ResidenceAddress = null,
            SecondaryPowerSource = null
        };

        IReadOnlyList<ApprovalFactRow> changed = EmployeeApprovalDiff.ChangedOnly(
            EmployeeApprovalDiff.ForClientEdit(current, payload, "لاقط أ", "لاقط أ"));

        Assert.DoesNotContain(changed, row => row.Label == "SID");
        Assert.Contains(changed, row => row.Label == "العنوان" && row.PreviousValue == "طرطوس" && row.Value == EmployeeApprovalDiff.EmptyDisplay);
        Assert.Contains(changed, row => row.Label == "مصدر الكهرباء الفرعي" && row.PreviousValue == "طاقة شمسية");
    }

    [Fact]
    public void ForClientEdit_ShowsReceiverChangeByName()
    {
        Client current = new() { Name = "ليان", ReceiverId = 3 };
        ClientApprovalPayload payload = new() { Name = "ليان", ReceiverId = 8 };

        ApprovalFactRow? receiver = EmployeeApprovalDiff.ChangedOnly(
                EmployeeApprovalDiff.ForClientEdit(current, payload, "برج الشمال", "برج الجنوب"))
            .SingleOrDefault(row => row.Label == "اللاقط");

        Assert.NotNull(receiver);
        Assert.Equal("برج الشمال", receiver!.PreviousValue);
        Assert.Equal("برج الجنوب", receiver.Value);
    }

    [Fact]
    public void ForReceiverEdit_UsesPayloadValuesThatApprovalWillWrite()
    {
        Receiver current = new()
        {
            Name = "لاقط 1",
            IPAddress = "10.0.0.2",
            NetworkMask = "255.255.255.0",
            SectorId = 4,
            Latitude = 35.5,
            Longitude = 35.8,
            ElevationMeters = 120,
            AntennaHeightAglMeters = 8,
            IsActive = true
        };
        ReceiverEditApprovalPayload payload = new()
        {
            Name = "لاقط 1",
            IPAddress = "10.0.0.9",
            NetworkMask = null,
            SectorId = 7,
            Latitude = 35.5,
            Longitude = 35.8,
            ElevationMeters = null,
            AntennaHeightAglMeters = 8,
            IsActive = false
        };

        IReadOnlyList<ApprovalFactRow> changed = EmployeeApprovalDiff.ChangedOnly(
            EmployeeApprovalDiff.ForReceiverEdit(current, payload, "مرسل أ", "مرسل ب"));

        Assert.Contains(changed, row => row.Label == "عنوان IP" && row.PreviousValue == "10.0.0.2" && row.Value == "10.0.0.9");
        Assert.Contains(changed, row => row.Label == "قناع الشبكة" && row.Value == EmployeeApprovalDiff.EmptyDisplay);
        Assert.Contains(changed, row => row.Label == "المرسل" && row.PreviousValue == "مرسل أ" && row.Value == "مرسل ب");
        Assert.Contains(changed, row => row.Label == "الارتفاع (م)" && row.PreviousValue == "120" && row.Value == EmployeeApprovalDiff.EmptyDisplay);
        Assert.Contains(changed, row => row.Label == "مفعّل" && row.PreviousValue == "نعم" && row.Value == "لا");
        Assert.DoesNotContain(changed, row => row.Label == "الاسم");
    }
}
