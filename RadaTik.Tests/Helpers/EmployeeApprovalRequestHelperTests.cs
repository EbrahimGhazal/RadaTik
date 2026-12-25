using RadaTik.Helpers;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class EmployeeApprovalRequestHelperTests
{
    [Fact]
    public void BuildClientCreate_CompactNotes_ParsesWithoutPayload()
    {
        string notes = EmployeeApprovalRequestHelper.BuildClientCreate(42);

        Assert.Equal("EMP_REQ:CLIENT_CREATE:42", notes);
        Assert.True(EmployeeApprovalRequestHelper.TryParse(notes, out EmployeeApprovalRequestKind kind, out int entityId, out string? payloadJson));
        Assert.Equal(EmployeeApprovalRequestKind.ClientCreate, kind);
        Assert.Equal(42, entityId);
        Assert.Null(payloadJson);
    }

    [Fact]
    public void BuildClientCreate_WithPortalCredentials_KeepsCompactPayload()
    {
        string notes = EmployeeApprovalRequestHelper.BuildClientCreate(7, "portal-user", "portal-pass");

        Assert.True(notes.Length <= 3900);
        Assert.True(EmployeeApprovalRequestHelper.TryParse(notes, out EmployeeApprovalRequestKind kind, out int entityId, out string? payloadJson));
        Assert.Equal(EmployeeApprovalRequestKind.ClientCreate, kind);
        Assert.Equal(7, entityId);
        ClientApprovalPayload? payload = EmployeeApprovalRequestHelper.DeserializePayload<ClientApprovalPayload>(payloadJson);
        Assert.NotNull(payload);
        Assert.Equal("portal-user", payload!.DbUserName);
        Assert.Equal("portal-pass", payload.DbPassword);
        Assert.Null(payload.UserName);
    }

    [Fact]
    public void BuildClientEdit_WithArabicFields_FitsWithinNotesLimit()
    {
        ClientApprovalPayload payload = new()
        {
            Name = "وائل سلوم",
            SID = "04010070756",
            PhoneNumber = "0991888174",
            ResidenceAddress = "اللاذقية - مشروع الزراعة - بناء طويل العنوان للاختبار",
            Occupation = "مهندس مدني",
            Workplace = "شركة المقاولات العامة",
            Building = "بناء رقم 12",
            Floor = "الرابع",
            Apartment = "ب",
            PowerSource = "كهرباء عامة",
            SecondaryPowerSource = "طاقة شمسية",
            Latitude = 35.531234,
            Longitude = 35.781234,
            ReceiverId = 12,
            IsVip = false
        };

        string? notes = EmployeeApprovalRequestHelper.BuildClientEdit(4645, payload);
        Assert.False(string.IsNullOrWhiteSpace(notes));
        Assert.True(notes!.Length <= 3900);
        Assert.True(EmployeeApprovalRequestHelper.TryParse(notes, out EmployeeApprovalRequestKind kind, out int entityId, out string? payloadJson));
        Assert.Equal(EmployeeApprovalRequestKind.ClientEdit, kind);
        Assert.Equal(4645, entityId);
        ClientApprovalPayload? parsed = EmployeeApprovalRequestHelper.DeserializePayload<ClientApprovalPayload>(payloadJson);
        Assert.NotNull(parsed);
        Assert.Equal("وائل سلوم", parsed!.Name);
        Assert.Equal("04010070756", parsed.SID);
        Assert.Null(parsed.Password);
        Assert.Null(parsed.UserName);
    }

    [Fact]
    public void TryParse_SupportsLegacyUriEncodedPayload()
    {
        string json = "{\"Name\":\"Test\",\"PhoneNumber\":\"0991\"}";
        string legacy = "EMP_REQ:CLIENT_EDIT:99:" + Uri.EscapeDataString(json);

        Assert.True(EmployeeApprovalRequestHelper.TryParse(legacy, out EmployeeApprovalRequestKind kind, out int entityId, out string? payloadJson));
        Assert.Equal(EmployeeApprovalRequestKind.ClientEdit, kind);
        Assert.Equal(99, entityId);
        ClientApprovalPayload? payload = EmployeeApprovalRequestHelper.DeserializePayload<ClientApprovalPayload>(payloadJson);
        Assert.NotNull(payload);
        Assert.Equal("Test", payload!.Name);
    }

    [Theory]
    [InlineData("EMP_REQ:CLIENT_CREATE:10", "Clients", true)]
    [InlineData("EMP_REQ:RECEIVER_CREATE:3", "Receivers", true)]
    [InlineData("SECTOR_CREATE_PENDING:9;Network:2", "Sectors", true)]
    [InlineData("اشتراك شهري", "Reports", false)]
    [InlineData(null, "Reports", false)]
    public void IsInternalEmployeeApproval_DetectsCompanyManagerOnlyRequests(string? notes, string? featureKey, bool expected)
    {
        Assert.Equal(expected, EmployeeApprovalRequestHelper.IsInternalEmployeeApproval(notes, featureKey));
    }
}
