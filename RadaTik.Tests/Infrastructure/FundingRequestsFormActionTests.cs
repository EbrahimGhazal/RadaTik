using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace RadaTik.Tests.Infrastructure;

public class FundingRequestsFormActionTests : IClassFixture<RadaTikWebApplicationFactory>
{
    private readonly RadaTikWebApplicationFactory _factory;
    public FundingRequestsFormActionTests(RadaTikWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public void Named_route_approve_form_action_is_correct_with_funding_ambient()
    {
        using var scope = _factory.Services.CreateScope();
        var lg = scope.ServiceProvider.GetRequiredService<LinkGenerator>();
        var http = new DefaultHttpContext();
        http.Request.Path = "/systemAdmin/fundingRequests";
        http.Request.RouteValues["area"] = "SystemAdmin";
        http.Request.RouteValues["controller"] = "FundingRequests";
        http.Request.RouteValues["action"] = "Index";

        string? named = lg.GetPathByName(http, "systemAdmin-collectionPointTopUpRequests", new RouteValueDictionary
        {
            ["action"] = "Approve"
        });
        string? byAction = lg.GetPathByAction(http, "Approve", "CollectionPointTopUpRequests", new { area = "SystemAdmin" });

        Assert.Equal("/systemAdmin/collectionPointTopUpRequests/Approve", named);
        Assert.Equal("/systemAdmin/collectionPointTopUpRequests/Approve", byAction);
    }
}
