using System.Net;
using Xunit;

namespace RadaTik.Tests.Infrastructure;

public sealed class BootstrapCascadeLayerTests : IClassFixture<RadaTikWebApplicationFactory>
{
    private readonly RadaTikWebApplicationFactory _factory;

    public BootstrapCascadeLayerTests(RadaTikWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/Account/login")]
    [InlineData("/Account/ForgotPassword")]
    [InlineData("/Account/RegisterNetworkAdmin")]
    public async Task PublicAuthPages_LoadBootstrapThroughVendorLayer(string path)
    {
        using HttpClient client = _factory.CreateClient();
        using HttpResponseMessage response = await client.GetAsync(path);
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/css/cascade-vendor-bootstrap.css", html);
        Assert.DoesNotContain("cdn.jsdelivr.net/npm/bootstrap@5.3.8/dist/css/bootstrap.rtl.min.css", html);
    }

    [Fact]
    public async Task VendorLayerStylesheets_AreServed()
    {
        using HttpClient client = _factory.CreateClient();

        using HttpResponseMessage cascade = await client.GetAsync("/css/cascade-vendor-bootstrap.css");
        string cascadeCss = await cascade.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, cascade.StatusCode);
        Assert.Contains("@layer vendor", cascadeCss);
        Assert.Contains("layer(vendor)", cascadeCss);

        using HttpResponseMessage bootstrap = await client.GetAsync("/lib/bootstrap/css/bootstrap.rtl.min.css");
        Assert.Equal(HttpStatusCode.OK, bootstrap.StatusCode);
    }
}
