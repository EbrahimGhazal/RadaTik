using System.Net;
using Microsoft.Extensions.DependencyInjection;
using RadaTik.Data;
using Xunit;

namespace RadaTik.Tests.Infrastructure;

public sealed class RetiredSpaAndHealthTests : IClassFixture<RadaTikWebApplicationFactory>
{
    private readonly RadaTikWebApplicationFactory _factory;

    public RetiredSpaAndHealthTests(RadaTikWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/app")]
    [InlineData("/app/login")]
    [InlineData("/app/manager")]
    [InlineData("/app/assets/index.js")]
    [InlineData("/app/mock/db.json")]
    public async Task RetiredSpaPaths_ReturnNotFound(string path)
    {
        using HttpClient client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        using HttpResponseMessage response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task SpaAuthApi_IsRemoved()
    {
        using HttpClient client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        using HttpResponseMessage response = await client.GetAsync("/api/spa-auth/me");
        // المسار المحذوف يطابق المسار التقليدي، وسياسة الرفض الافتراضي تحوّل الزائر غير المسجّل إلى الدخول.
        Assert.True(
            response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Redirect or HttpStatusCode.Found,
            $"Expected the retired SPA auth API to be unavailable, got {(int)response.StatusCode}.");
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        if (response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found)
        {
            Assert.Contains("/Account/login", response.Headers.Location?.OriginalString ?? "", StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task LoginPage_StillRenders()
    {
        using HttpClient client = _factory.CreateClient();
        using HttpResponseMessage response = await client.GetAsync("/Account/login");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CompanyClientsRoute_RedirectsAnonymousUserToLogin()
    {
        using HttpClient client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        using HttpResponseMessage response = await client.GetAsync("/networkManager/Clients");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/login", response.Headers.Location?.OriginalString ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HealthCheck_UsesRegisteredDbContextProvider()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal("Microsoft.EntityFrameworkCore.InMemory", db.Database.ProviderName);
    }

    [Fact]
    public async Task HealthEndpoint_DoesNotExposeConnectionDetails()
    {
        using HttpClient client = _factory.CreateClient();
        using HttpResponseMessage response = await client.GetAsync("/health");
        string body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", body);
        Assert.DoesNotContain("Server=", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password", body, StringComparison.OrdinalIgnoreCase);
    }
}
