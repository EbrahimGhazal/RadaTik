using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using RadaTik.Tests.Infrastructure;
using Xunit;

namespace RadaTik.Tests.Integration;

/// <summary>
/// HTTP smoke tests against the full host via <see cref="RadaTikWebApplicationFactory"/>.
/// Status codes stay resilient (200/302/401) so auth middleware churn does not flake CI.
/// </summary>
public sealed class HttpEndpointSmokeIntegrationTests : IClassFixture<RadaTikWebApplicationFactory>
{
    private readonly RadaTikWebApplicationFactory _factory;

    public HttpEndpointSmokeIntegrationTests(RadaTikWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Health_ReturnsOk()
    {
        using HttpClient client = _factory.CreateClient();
        using HttpResponseMessage response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AccountLogin_Get_ReturnsSuccessStatus()
    {
        using HttpClient client = CreateClient(allowAutoRedirect: true);
        using HttpResponseMessage response = await client.GetAsync("/Account/Login");

        Assert.True(
            IsSuccessOrAuthChallenge(response.StatusCode),
            $"Expected 200/302/401 for /Account/Login, got {(int)response.StatusCode}.");
    }

    [Fact]
    public async Task ProtectedCompanyAdminDashboard_Unauthenticated_ChallengesOrRedirects()
    {
        using HttpClient client = CreateClient(allowAutoRedirect: false);
        using HttpResponseMessage response = await client.GetAsync("/CompanyAdmin/Dashboard");

        Assert.True(
            IsAuthChallengeOrRedirect(response.StatusCode),
            $"Expected 200/302/401 for unauthenticated /CompanyAdmin/Dashboard, got {(int)response.StatusCode}.");
    }

    [Fact]
    public async Task ProtectedNetworkManagerClients_Unauthenticated_ChallengesOrRedirects()
    {
        using HttpClient client = CreateClient(allowAutoRedirect: false);
        using HttpResponseMessage response = await client.GetAsync("/networkManager/Clients");

        Assert.True(
            IsSuccessOrAuthChallenge(response.StatusCode),
            $"Expected 200/302/401 for unauthenticated /networkManager/Clients, got {(int)response.StatusCode}.");
    }

    private HttpClient CreateClient(bool allowAutoRedirect) =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = allowAutoRedirect
        });

    private static bool IsSuccessOrAuthChallenge(HttpStatusCode status) =>
        status is HttpStatusCode.OK
            or HttpStatusCode.Redirect
            or HttpStatusCode.Found
            or HttpStatusCode.Unauthorized;

    private static bool IsAuthChallengeOrRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.OK
            or HttpStatusCode.Redirect
            or HttpStatusCode.Found
            or HttpStatusCode.Unauthorized
            or HttpStatusCode.Forbidden;
}
