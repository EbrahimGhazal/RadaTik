using Microsoft.AspNetCore.Http;
using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Security;

public sealed class SameOriginRequestGuardTests
{
    [Fact]
    public void Accepts_matching_Origin_host()
    {
        DefaultHttpContext context = new();
        context.Request.Host = new HostString("radatik.com");
        context.Request.Headers.Origin = "https://radatik.com";
        Assert.True(SameOriginRequestGuard.IsSameOrigin(context.Request));
    }

    [Fact]
    public void Rejects_foreign_Origin_host()
    {
        DefaultHttpContext context = new();
        context.Request.Host = new HostString("radatik.com");
        context.Request.Headers.Origin = "https://evil.example";
        Assert.False(SameOriginRequestGuard.IsSameOrigin(context.Request));
    }

    [Fact]
    public void Accepts_matching_Referer_when_Origin_missing()
    {
        DefaultHttpContext context = new();
        context.Request.Host = new HostString("www.radatik.com");
        context.Request.Headers.Referer = "https://www.radatik.com/ClientPortal/MyTraffic";
        Assert.True(SameOriginRequestGuard.IsSameOrigin(context.Request));
    }
}
