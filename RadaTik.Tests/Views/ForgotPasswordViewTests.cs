using Xunit;

namespace RadaTik.Tests.Views;

public class ForgotPasswordViewTests
{
    private static string ViewPath => Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory,
        "..", "..", "..", "..",
        "RadaTik", "Views", "Account", "ForgotPassword.cshtml"));

    [Fact]
    public void ForgotPassword_HidesEmailMethod_AndUsesAccountLookupOnly()
    {
        Assert.True(File.Exists(ViewPath), $"Missing view: {ViewPath}");
        string html = File.ReadAllText(ViewPath);
        Assert.Contains("AccountLookup", html);
        Assert.Contains("اسم المستخدم أو البريد أو الجوال", html);
        Assert.Contains("يُوجَّه طلبك تلقائياً", html);
        Assert.DoesNotContain("عبر البريد الإلكتروني", html);
        Assert.DoesNotContain("methodEmail", html);
        Assert.Contains("value=\"2\"", html); // AdminRequest hidden field
        Assert.Contains("asp-validation-for=\"AccountLookup\"", html);
        Assert.Contains("asp-validation-summary=\"ModelOnly\"", html);
    }
}
