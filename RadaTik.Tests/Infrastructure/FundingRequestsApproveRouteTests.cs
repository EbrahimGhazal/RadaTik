using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace RadaTik.Tests.Infrastructure;

public class FundingRequestsApproveRouteTests : IClassFixture<RadaTikWebApplicationFactory>
{
    private readonly RadaTikWebApplicationFactory _factory;
    public FundingRequestsApproveRouteTests(RadaTikWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public void Approve_urls_do_not_leak_into_fundingRequests_path()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        LinkGenerator lg = scope.ServiceProvider.GetRequiredService<LinkGenerator>();
        DefaultHttpContext http = new();
        http.Request.Path = "/systemAdmin/fundingRequests";
        http.Request.RouteValues["area"] = "SystemAdmin";
        http.Request.RouteValues["controller"] = "FundingRequests";
        http.Request.RouteValues["action"] = "Index";

        string? cp = lg.GetPathByAction(http, action: "Approve", controller: "CollectionPointTopUpRequests", values: new { area = "SystemAdmin" });
        string? co = lg.GetPathByAction(http, action: "Approve", controller: "TopUpRequests", values: new { area = "SystemAdmin" });
        string? named = lg.GetPathByName(http, "systemAdmin-collectionPointTopUpRequests", values: new { action = "Approve" });

        Assert.Equal("/systemAdmin/collectionPointTopUpRequests/Approve", cp);
        Assert.Equal("/systemAdmin/topUpRequests/Approve", co);
        Assert.Equal("/systemAdmin/collectionPointTopUpRequests/Approve", named);
        Assert.DoesNotContain("fundingRequests", cp ?? "", StringComparison.OrdinalIgnoreCase);
    }
}
