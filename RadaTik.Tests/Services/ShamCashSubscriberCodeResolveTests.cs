using RadaTik.Services.Payments;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ShamCashSubscriberCodeResolveTests
{
    [Fact]
    public void Build_KnownClient_MatchesExpectedSuffix()
    {
        // company 1 + phone 0966284236 + client 2302
        string code = SmartPaySubscriberCode.Build(1, "0966284236", 2302);
        Assert.Equal("109662842362302", code);
        Assert.EndsWith("2302", code);
    }
}
