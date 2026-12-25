using RadaTik.Security;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class MikroTikSecretPasswordTests
{
    [Fact]
    public void RequirePlaintextForRouter_DecryptsStoredCipher_AndNeverReturnsPrefix()
    {
        string? stored = SensitiveDataProtector.Protect("subscriber-secret");

        string plain = MikroTikSecretPassword.RequirePlaintextForRouter(stored);

        Assert.Equal("subscriber-secret", plain);
        Assert.DoesNotContain("enc::", plain);
    }

    [Theory]
    [InlineData("enc::not-a-router-password")]
    [InlineData("********")]
    [InlineData("")]
    [InlineData(null)]
    public void IsUsableRouterPassword_RejectsCipherMaskedAndEmpty(string? value)
    {
        Assert.False(MikroTikSecretPassword.IsUsableRouterPassword(value));
        Assert.Null(MikroTikSecretPassword.ReadFromRouter(value));
    }

    [Fact]
    public void RequirePlaintextForRouter_RejectsCipherThatCannotBeDecrypted()
    {
        Assert.Throws<InvalidOperationException>(
            () => MikroTikSecretPassword.RequirePlaintextForRouter("enc::not-valid-cipher"));
    }

    [Fact]
    public void ResolveApiPort_MovesDefaultApiPortToSslPortWhenSslEnabled()
    {
        Assert.Equal(8728, MikroTikConnectionSupport.ResolveApiPort(new RadaTik.Models.MikroTikServer { Port = 8728 }));
        Assert.Equal(8729, MikroTikConnectionSupport.ResolveApiPort(new RadaTik.Models.MikroTikServer { Port = 8728, UseApiSsl = true }));
        Assert.Equal(8729, MikroTikConnectionSupport.ResolveApiPort(new RadaTik.Models.MikroTikServer { Port = 8729 }));
    }

    [Fact]
    public void ClientEditView_DoesNotEmbedStoredSubscriberPassword()
    {
        string text = File.ReadAllText(FindRepoFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "Edit.cshtml"));
        Assert.DoesNotContain("@Model.Password", text);
        Assert.Contains("hiddenPassword", text);
        Assert.Contains("اتركه فارغاً للإبقاء على كلمة المرور الحالية", text);
    }

    [Fact]
    public void MikroTikServerEditView_DoesNotEmbedStoredApiPassword()
    {
        string text = File.ReadAllText(FindRepoFile("RadaTik", "Areas", "CompanyAdmin", "Views", "MikroTikServers", "Edit.cshtml"));
        Assert.DoesNotContain("<input asp-for=\"Pass\"", text);
        Assert.Contains("name=\"Pass\" id=\"Pass\"", text);
        Assert.Contains("يشفر قناة الإدارة فقط", text);
    }

    private static string FindRepoFile(params string[] relativeParts)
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
