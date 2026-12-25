using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RadaTik.Tests.Infrastructure;
using Xunit;

namespace RadaTik.Tests.Security;

public sealed class AuthorizationFallbackTests : IClassFixture<RadaTikWebApplicationFactory>
{
    private readonly RadaTikWebApplicationFactory _factory;

    public AuthorizationFallbackTests(RadaTikWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void FallbackPolicy_RequiresAuthenticatedUser()
    {
        AuthorizationOptions options = _factory.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value;
        Assert.NotNull(options.FallbackPolicy);
        Assert.Contains(options.FallbackPolicy!.Requirements, requirement =>
            requirement is Microsoft.AspNetCore.Authorization.Infrastructure.DenyAnonymousAuthorizationRequirement);
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/llms.txt")]
    [InlineData("/llms-full.txt")]
    [InlineData("/.well-known/security.txt")]
    [InlineData("/Account/login")]
    [InlineData("/Account/RegisterNetworkAdmin")]
    [InlineData("/RadaTik")]
    [InlineData("/Home/Privacy")]
    [InlineData("/Account/AccessDenied")]
    [InlineData("/Account/ForgotPassword")]
    [InlineData("/calibrate/Join")]
    [InlineData("/robots.txt")]
    public async Task PublicEndpoints_RemainReachableAnonymously(string path)
    {
        using HttpClient client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        using HttpResponseMessage response = await client.GetAsync(path);
        Assert.True(
            response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Redirect or HttpStatusCode.MovedPermanently,
            $"{path} returned {(int)response.StatusCode}");
    }

    [Fact]
    public async Task ComparePlans_IsNotChallengedForAnonymousUsers()
    {
        using HttpClient client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        using HttpResponseMessage response = await client.GetAsync("/ClientPortal/ComparePlans");
        Assert.NotEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("/Account/login", response.Headers.Location?.OriginalString ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Root_RedirectsAnonymouslyToPublicSite()
    {
        using HttpClient client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        using HttpResponseMessage response = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal("/RadaTik", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task RegisterEmployee_RequiresLogin()
    {
        using HttpClient client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        using HttpResponseMessage response = await client.GetAsync("/Account/Register");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/login", response.Headers.Location?.OriginalString ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PrivateUpload_IsHiddenFromAnonymousUsers()
    {
        using HttpClient client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        using HttpResponseMessage response = await client.GetAsync("/uploads/receipts/missing.jpg");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
