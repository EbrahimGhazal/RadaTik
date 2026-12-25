using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ClientEditMikroTikOptInViewTests
{
    [Fact]
    public void CompanyAdminEdit_RequiresExplicitMikroTikOptIn()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "Edit.cshtml"));
        Assert.Contains("applyMikroTikChanges", text);
        Assert.Contains("تعديل بيانات المشترك على مايكروتك", text);
        Assert.Contains("حفظ التعديلات يطبّق اسم المستخدم وكلمة المرور والسيرفر والسرعة والحالة على المايكروتك", text);
        Assert.Contains("mikroTikEditFields", text);
        Assert.Contains("name=\"dbUserName\"", text);
        Assert.Contains("name=\"dbPassword\"", text);
        Assert.Contains("اسم المستخدم (قاعدة البيانات)", text);
        Assert.Contains("originalUserName", text);
        Assert.Contains("data-original-username", text);
        Assert.Contains("js-locked-cred", text);
        Assert.DoesNotContain("التعديلات هنا تنفذ مباشرة على المايكروتك.", text);
        Assert.DoesNotContain("للعرض فقط. تغيير كلمة مرور البوابة يتم من أدوات إدارة الحسابات عند الحاجة.", text);
    }

    [Fact]
    public void CompanyAdminEdit_ShowsSubscriptionDatesAndLiveConnection()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "Edit.cshtml"));
        Assert.Contains("تاريخ الاشتراك", text);
        Assert.Contains("تاريخ آخر تجديد", text);
        Assert.Contains("تاريخ التجديد التالي", text);
        Assert.Contains("LiveSession", text);
        Assert.Contains("السيرفر المتصل", text);
        Assert.Contains("client-edit-summary", text);
    }

    [Fact]
    public void CompanyAdminEdit_ReloadsSpeedsForSelectedMikroTikAndCurrentProfile()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "Edit.cshtml"));
        string js = File.ReadAllText(FindFile("RadaTik", "wwwroot", "js", "client-edit.js"));
        Assert.Contains("profileSelect", view);
        Assert.Contains("currentProfileId", view);
        Assert.Contains("currentProfileId=", js);
        Assert.Contains("profilesUrl", js);
        Assert.Contains("restoreUntouchedMikroTikUserName", js);
        Assert.Contains("originalUserName", js);
        Assert.Contains("data-user-edited", js);
        Assert.DoesNotContain("sameExceptCase", js);
        Assert.DoesNotContain("toLowerCase()", js);
        Assert.Contains("مايكروتك حسّاس لحالة الأحرف", view);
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
