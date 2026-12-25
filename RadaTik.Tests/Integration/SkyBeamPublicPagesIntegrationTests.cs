using System.Net;
using Microsoft.Extensions.DependencyInjection;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Tests.Infrastructure;
using Xunit;

namespace RadaTik.Tests.Integration;

public sealed class SkyBeamPublicPagesIntegrationTests : IClassFixture<RadaTikWebApplicationFactory>
{
    private readonly RadaTikWebApplicationFactory _factory;

    public SkyBeamPublicPagesIntegrationTests(RadaTikWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/skyBeam")]
    [InlineData("/skyBeam/Packages")]
    [InlineData("/skyBeam/Services")]
    public async Task PublicSubscriberPages_RenderFactualCopyWithoutDuplicatedMbps(string path)
    {
        using HttpClient client = _factory.CreateClient();
        using HttpResponseMessage response = await client.GetAsync(path);
        string body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("Mbps Mbps", body);
        Assert.DoesNotContain("أسرع إنترنت في المنطقة", body);
        Assert.DoesNotContain("راوتر مجاني", body);
        Assert.DoesNotContain("تركيب مجاني", body);
        Assert.DoesNotContain("دعم 24/7", body);
        Assert.DoesNotContain("مدار الساعة", body);
        Assert.Contains("0959100465", body);
    }

    [Fact]
    public async Task PackagesPage_RendersDownloadAndUploadWithoutDuplicatedMbps()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        Network network = new() { Name = "RadaTik" };
        db.Networks.Add(network);
        await db.SaveChangesAsync();

        MikroTikServer server = new()
        {
            Name = "Public-Seed",
            Host = "127.0.0.1",
            User = "seed",
            Pass = "seed",
            NetworkId = network.Id
        };
        db.MikroTikServers.Add(server);
        await db.SaveChangesAsync();

        db.Profiles.Add(new Profile
        {
            Name = "400Mbps",
            NetworkId = network.Id,
            MikroTikServerId = server.Id,
            IsActive = true,
            IsForNewClients = true,
            IsVisibleToSubscriber = true,
            Type = ProfileType.Internet,
            BillingCycle = BillingCycle.Monthly,
            Price = 50,
            DownloadSpeed = 200,
            DownloadSpeedUnit = SpeedUnit.Mbps,
            UploadSpeed = 400,
            UploadSpeedUnit = SpeedUnit.Mbps
        });
        await db.SaveChangesAsync();

        using HttpClient client = _factory.CreateClient();
        using HttpResponseMessage response = await client.GetAsync("/skyBeam/Packages");
        string body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("400Mbps", body);
        Assert.Contains("package-speed-number\">200</span>", body);
        Assert.Contains("package-speed-unit\">Mbps</span>", body);
        Assert.Contains("سرعة الرفع: 400 Mbps", body);
        Assert.DoesNotContain("Mbps Mbps", body);
        Assert.DoesNotContain("200 Mbps Mbps", body);
    }
}
