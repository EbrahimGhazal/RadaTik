using Xunit;

namespace RadaTik.Tests.Views;

public sealed class SelfProfileViewTests
{
    [Fact]
    public void EmployeeProfile_AllowsPersonalFieldsAndSystemPasswordOnly()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyEmployee", "Views", "Account", "Profile.cshtml"));
        Assert.Contains("asp-for=\"FullName\"", text);
        Assert.Contains("asp-for=\"Email\"", text);
        Assert.Contains("asp-for=\"PhoneNumber\"", text);
        Assert.Contains("_ProfileAddressPicker", text);
        Assert.Contains("asp-validation-for=\"Address\"", text);
        Assert.Contains("كلمة مرور النظام", text);
        Assert.Contains("لا يمكن تغيير بيانات MikroTik", text);
        Assert.Contains("value=\"@Model.UserName\" disabled", text);
        Assert.Contains("asp-area=\"CompanyEmployee\"", text);
        Assert.Contains("asp-controller=\"Account\"", text);
        Assert.Contains("asp-action=\"UpdateProfile\"", text);
        Assert.Contains("asp-action=\"ChangePassword\"", text);
        Assert.Contains("TwoFactorSettings", text);
        Assert.DoesNotContain("asp-for=\"UserName\"", text);
        Assert.DoesNotContain("/networkManager/Account/", text);
    }

    [Fact]
    public void CompanyAdminProfile_AllowsFullPersonalFieldsAndLocksLoginUserName()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Account", "Profile.cshtml"));
        Assert.Contains("asp-for=\"FullName\"", text);
        Assert.Contains("asp-for=\"Email\"", text);
        Assert.Contains("asp-for=\"PhoneNumber\"", text);
        Assert.Contains("_ProfileAddressPicker", text);
        Assert.Contains("asp-validation-for=\"Address\"", text);
        Assert.Contains("بيانات MikroTik لا تُعدَّل من هنا", text);
        Assert.DoesNotContain("لا يمكن تعديل الاسم الكامل من هذه الصفحة", text);
        Assert.Contains("value=\"@Model.UserName\" disabled", text);
        Assert.Contains("TwoFactorSettings", text);
        Assert.Contains("nm-account-profile-page", text);
        Assert.Contains("nm-account-profile.css", text);
        Assert.Contains("id=\"nmProfilePersonal\"", text);
        Assert.Contains("id=\"nmProfileLocation\"", text);
        Assert.Contains("id=\"nmProfileShamCash\"", text);
        Assert.Contains("id=\"nmProfileSecurity\"", text);
        Assert.Contains("id=\"companyAdminEditProfileBtn\"", text);
        Assert.Contains("id=\"nmProfilePasswordPanel\"", text);
        Assert.Contains("nm-profile-edit-only", text);
        Assert.Contains("id=\"nmProfileLocationHint\"", text);
        Assert.Contains("nm-profile-card__copy", text);
        Assert.DoesNotContain("onclick=", text);
    }

    [Fact]
    public void SystemAdminProfile_AllowsFullNameAndAddress()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Areas", "SystemAdmin", "Views", "Account", "Profile.cshtml"));
        Assert.Contains("asp-for=\"FullName\"", text);
        Assert.Contains("_ProfileAddressPicker", text);
        Assert.Contains("asp-validation-for=\"Address\"", text);
        Assert.DoesNotContain("للتعديل تواصل مع مدير النظام الأعلى", text);
        Assert.Contains("بيانات MikroTik لا تُعدَّل من هنا", text);
        Assert.Contains("TwoFactorSettings", text);
    }

    [Fact]
    public void CollectionPointProfile_AllowsPersonalFieldsWithoutMikroTik()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Areas", "CollectionPoint", "Views", "Account", "Profile.cshtml"));
        Assert.Contains("asp-for=\"FullName\"", text);
        Assert.Contains("asp-for=\"Email\"", text);
        Assert.Contains("asp-for=\"PhoneNumber\"", text);
        Assert.Contains("_ProfileAddressPicker", text);
        Assert.Contains("asp-validation-for=\"Address\"", text);
        Assert.Contains("لا تُرسل إلى MikroTik", text);
        Assert.Contains("asp-area=\"CollectionPoint\"", text);
        Assert.Contains("TwoFactorSettings", text);
    }

    [Fact]
    public void ProfileAddressPicker_AllowsTypingMapClickAndDeviceLocation()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Views", "Shared", "_ProfileAddressPicker.cshtml"));
        Assert.Contains("name=\"Address\"", text);
        Assert.Contains("name=\"AddressLatitude\"", text);
        Assert.Contains("name=\"AddressLongitude\"", text);
        Assert.Contains("تحديد موقعي", text);
        Assert.Contains("كتابة الموقع من الخريطة", text);
        Assert.Contains("navigator.geolocation", text);
        Assert.Contains("L.map", text);
        Assert.Contains("nominatim.openstreetmap.org/reverse", text);
    }

    [Fact]
    public void HeaderUserDropdown_LinksEveryRoleToSelfProfile()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Views", "Shared", "_HeaderUserDropdown.cshtml"));
        Assert.Contains("networkManager-account-profile", text);
        Assert.Contains("systemAdmin-account-profile", text);
        Assert.Contains("employee-profile", text);
        Assert.Contains("collectionPoint-profile", text);
        Assert.Contains("clientPortal-actions", text);
        Assert.Contains("MyProfile", text);
    }

    [Fact]
    public void EmployeeClientEdit_LocksMikroTikUsernameAndPassword()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "Edit.cshtml"));
        Assert.Contains("bool isEmployee = ViewBag.IsEmployee ?? false", text);
        Assert.Contains("لا يمكن للموظف تعديل بيانات المايكروتك", text);
        Assert.Contains("name=\"UserName\" id=\"hiddenUserName\"", text);
        Assert.Contains("name=\"Password\" id=\"hiddenPassword\"", text);
        Assert.Contains("@if (isAdmin)", text);
        Assert.Contains("id=\"mikroTikEditPanel\"", text);
    }

    private static string FindFile(params string[] relativeParts)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(new[] { dir }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException("لم يتم العثور على الملف: " + Path.Combine(relativeParts));
    }
}
