using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Security;

public sealed class PublicFormGuardTests
{
    [Fact]
    public void HumanSubmission_IsAccepted()
    {
        HttpRequest request = FormRequest(honeypot: "", openedAt: DateTimeOffset.UtcNow.AddSeconds(-8));

        Assert.False(PublicFormGuard.IsAutomated(request, out string reason));
        Assert.Equal(string.Empty, reason);
    }

    [Fact]
    public void Honeypot_IsRejected()
    {
        HttpRequest request = FormRequest(honeypot: "https://spam.example", openedAt: DateTimeOffset.UtcNow.AddSeconds(-8));

        Assert.True(PublicFormGuard.IsAutomated(request, out string reason));
        Assert.Equal("honeypot", reason);
    }

    [Fact]
    public void InstantSubmit_IsRejected()
    {
        HttpRequest request = FormRequest(honeypot: "", openedAt: DateTimeOffset.UtcNow);

        Assert.True(PublicFormGuard.IsAutomated(request, out string reason));
        Assert.Equal("too-fast", reason);
    }

    [Fact]
    public void MissingStamp_IsRejected()
    {
        var context = new DefaultHttpContext();
        context.Request.Form = new FormCollection(new Dictionary<string, StringValues>
        {
            [PublicFormGuard.HoneypotField] = string.Empty,
        });

        Assert.True(PublicFormGuard.IsAutomated(context.Request, out string reason));
        Assert.Equal("missing-stamp", reason);
    }

    private static HttpRequest FormRequest(string honeypot, DateTimeOffset openedAt)
    {
        var context = new DefaultHttpContext();
        context.Request.Form = new FormCollection(new Dictionary<string, StringValues>
        {
            [PublicFormGuard.HoneypotField] = honeypot,
            [PublicFormGuard.OpenedAtField] = openedAt.ToUnixTimeMilliseconds().ToString(),
        });
        return context.Request;
    }
}
