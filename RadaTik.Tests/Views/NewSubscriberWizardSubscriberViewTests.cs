using Xunit;

namespace RadaTik.Tests.Views;

public sealed class NewSubscriberWizardSubscriberViewTests
{
    [Fact]
    public void SubscriberStep_IncludesOccupationWorkplaceAndVip()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "NewSubscriberWizard", "Subscriber.cshtml"));
        Assert.Contains("asp-for=\"Occupation\"", text);
        Assert.Contains("asp-for=\"Workplace\"", text);
        Assert.Contains("asp-for=\"Building\"", text);
        Assert.Contains("asp-for=\"Floor\"", text);
        Assert.Contains("asp-for=\"PowerSource\"", text);
        Assert.Contains("asp-for=\"Latitude\"", text);
        Assert.Contains("asp-for=\"TelegramChatId\"", text);
        Assert.Contains("asp-for=\"NationalIdFront\"", text);
        Assert.Contains("asp-for=\"NationalIdBack\"", text);
        Assert.Contains("js-national-id-image", text);
        Assert.Contains("~/js/national-id-image.js", text);
        Assert.Contains("MaxNationalIdImageBytes", text);
        Assert.Contains("NationalIdImageHint", text);
        Assert.Contains("asp-for=\"Service\"", text);
        Assert.Contains("الهوية والتواصل", text);
        Assert.Contains("السكن والموقع", text);
        Assert.Contains("حساب الخدمة", text);
        Assert.Contains("حساب النظام", text);
        Assert.Contains("التمييز والتفعيل", text);
        Assert.Contains("asp-for=\"IsVip\"", text);
        Assert.Contains("asp-for=\"VipNote\"", text);
        Assert.Contains("VipDiscountPercent", text);
        Assert.Contains("مجاني دائم", text);
        Assert.Contains("مشترك مميز (VIP)", text);
        Assert.Contains("VipDiscountPercent", text);
        Assert.Contains("مجاني دائم", text);
        Assert.Contains("asp-route=\"@ViewData[\"WizardRoute\"]\"", text);
        Assert.Contains("asp-route-action=\"Subscriber\"", text);

        string controller = File.ReadAllText(FindFile(
            "RadaTik", "Areas", "CompanyAdmin", "Controllers", "NewSubscriberWizardController.Subscriber.cs"));
        Assert.Contains("TelegramChatId = string.IsNullOrWhiteSpace(model.TelegramChatId)", controller);
        Assert.Contains("Building = string.IsNullOrWhiteSpace(model.Building)", controller);
        Assert.Contains("PowerSource = string.IsNullOrWhiteSpace(model.PowerSource)", controller);
        Assert.Contains("model.AcknowledgeOtherCompanyPhone", controller);
        Assert.Contains("ValidateNationalIdImage", controller);
        Assert.Contains("SaveWizardNationalIdImagesAsync", controller);
        Assert.Contains("IsNationalIdTooLarge", controller);
        Assert.Contains("IdentityDuplicateGuard", text);
    }

    [Fact]
    public void StartStep_PostsToNamedWizardRoute()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "NewSubscriberWizard", "Start.cshtml"));
        Assert.Contains("asp-route=\"@ViewData[\"WizardRoute\"]\"", text);
        Assert.Contains("asp-route-action=\"Start\"", text);
        Assert.DoesNotContain("asp-action=\"Start\"", text);
    }

    [Fact]
    public void SharedReceiverStep_ReloadsReceiversAfterSenderChange()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "NewSubscriberWizard", "SharedReceiver.cshtml"));
        Assert.Contains("data-server-id", view);
        Assert.Contains("data-sector-id", view);
        Assert.Contains("sectorMatcher", view);
        Assert.Contains("receiverMatcher", view);
        Assert.Contains("no-select2", view);
        Assert.Contains("لا يوجد لاقط على هذا المرسل", view);
        Assert.Contains("بانتظار التفعيل", view);
        Assert.DoesNotContain("GetSectorsByServer", view);
        Assert.DoesNotContain("$('#sectorSelect').html", view);

        string controller = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Controllers", "NewSubscriberWizardController.cs"));
        string helpers = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Controllers", "NewSubscriberWizardController.Helpers.cs"));
        Assert.Contains("GetSectorsByServer(int? serverId)", helpers);
        Assert.Contains("SharedReceiverQuery", helpers);
        Assert.Contains("SharedSectorQuery", helpers);
        Assert.Contains("s.MikroTikServer != null && s.MikroTikServer.NetworkId == networkId", helpers);
        Assert.Contains("WizardSectorLookup", helpers);
        Assert.Contains("اللاقط المحدد غير متاح ضمن السيرفر/المرسل الحالي", controller);
        Assert.DoesNotContain("لا يوجد مشترك آخر عليه", controller);
    }

    [Fact]
    public void WizardController_UsesNamedRouteRedirects()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Controllers", "NewSubscriberWizardController.cs"));
        Assert.Contains("employee-new-subscriber-wizard", text);
        Assert.Contains("WizardRedirect(nameof(Subscriber))", text);
        Assert.DoesNotContain("return RedirectToAction(nameof(Start));", text);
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
