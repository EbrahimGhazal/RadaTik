using RadaTik.Domain.Clients;
using RadaTik.Models;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class ContractTemplateRendererTests
{
    [Fact]
    public void Render_ReplacesKnownVariables()
    {
        Client client = new()
        {
            Name = "أحمد محمد العلي",
            SID = "123",
            UserName = "ahmad",
            PhoneNumber = "0944",
            ResidenceAddress = "دمشق",
            Profile = new Profile
            {
                Name = "10M",
                DownloadSpeed = 10,
                DownloadSpeedUnit = SpeedUnit.Mbps,
                Price = 50000m,
                VATPercentage = 0m,
                MaxDevices = 2
            },
            Network = new Network { Name = "شبكة تجريبية" }
        };

        string html = ContractTemplateRenderer.Render(
            "مرحباً {{SubscriberName}} / {{FatherName}} / {{NationalID}} / {{NetworkName}} / {{Speed}} / {{MonthlyFee}}",
            client,
            new DateTime(2026, 5, 29));

        Assert.Contains("أحمد محمد العلي", html);
        Assert.Contains("محمد", html);
        Assert.Contains("123", html);
        Assert.Contains("شبكة تجريبية", html);
        Assert.Contains("10 Mbps", html);
        Assert.Contains("50", html);
    }

    [Fact]
    public void Render_HtmlEncodesVariableValues()
    {
        Client client = new()
        {
            Name = "<script>alert(1)</script>",
            SID = "123",
            UserName = "ahmad",
            PhoneNumber = "0944",
            Network = new Network { Name = "شبكة" }
        };

        string html = ContractTemplateRenderer.Render(
            "المشترك {{SubscriberName}}",
            client,
            new DateTime(2026, 5, 29));

        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Fact]
    public void FindUnknownVariables_FlagsUnsupportedToken()
    {
        IReadOnlyList<string> unknown = ContractTemplateRenderer.FindUnknownVariables(
            "نص {{UnknownVar}}",
            ContractTemplateRenderer.VariableLabels.Keys);

        Assert.Contains("{{UnknownVar}}", unknown);
    }
}
