using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ClientDetailsRevealPasswordsViewTests
{
    [Fact]
    public void CompanyAdminDetails_MasksPasswordsUntilAdminReauth()
    {
        string text = File.ReadAllText(FindView("Areas", "CompanyAdmin", "Views", "Clients", "Details.cshtml"));

        Assert.Contains("btnRevealClientPasswords", text);
        Assert.Contains("revealPasswordsModal", text);
        Assert.Contains("adminPasswordForReveal", text);
        Assert.Contains("RevealPasswords", text);
        Assert.Contains("client-pw-vault", text);
        Assert.Contains("passwordMatchChip", text);
        Assert.DoesNotContain("@Model.Password", text);
        Assert.DoesNotContain("MikroTikInfo.Password", text);
    }

    [Fact]
    public void RevealPasswordsAction_ExistsInControllerPartial()
    {
        string text = File.ReadAllText(FindController("ClientsController.RevealPasswords.cs"));

        Assert.Contains("RevealPasswords", text);
        Assert.Contains("CheckPasswordAsync", text);
        Assert.Contains("GetPPPoEUserInfo", text);
        Assert.Contains("SensitiveDataProtector.ToPlaintext", text);
        Assert.Contains("NetworkAdministrator", text);
    }

    private static string FindView(params string[] relativeParts)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(new[] { dir, "RadaTik" }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException("لم يتم العثور على العرض: " + Path.Combine(relativeParts));
    }

    private static string FindController(string fileName)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(dir, "RadaTik", "Controllers", fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException("لم يتم العثور على: Controllers/" + fileName);
    }
}
