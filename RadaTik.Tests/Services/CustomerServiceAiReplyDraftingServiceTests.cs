using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using RadaTik.Services.CustomerService;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class CustomerServiceAiReplyDraftingServiceTests
{
    [Fact]
    public void ParseDecision_ValidJson_ReturnsActionAndReply()
    {
        CustomerServiceAiReplyDraftingService sut = CreateSut();

        CustomerServiceAiDecision decision = sut.ParseDecision(
            """{"reply":"مرحباً","action":"create_ticket","reason":"outage"}""");

        Assert.Equal("مرحباً", decision.Reply);
        Assert.Equal("create_ticket", decision.Action);
        Assert.Equal("outage", decision.Reason);
    }

    [Fact]
    public void ParseDecision_PlainTextWithoutJson_FallsBackToNoneAction()
    {
        CustomerServiceAiReplyDraftingService sut = CreateSut();

        CustomerServiceAiDecision decision = sut.ParseDecision("نص حر بدون JSON صالح");

        Assert.Equal("نص حر بدون JSON صالح", decision.Reply);
        Assert.Equal("none", decision.Action);
    }

    [Fact]
    public void ParseDecision_MarkdownFencedJson_ExtractsEmbeddedDecision()
    {
        CustomerServiceAiReplyDraftingService sut = CreateSut();
        string content =
            """
            ```json
            {"reply":"تم","action":"handoff"}
            ```
            """;

        CustomerServiceAiDecision decision = sut.ParseDecision(content);

        Assert.Equal("تم", decision.Reply);
        Assert.Equal("handoff", decision.Action);
    }

    private static CustomerServiceAiReplyDraftingService CreateSut()
    {
        Mock<IHttpClientFactory> http = new(MockBehavior.Strict);
        IOptions<CustomerServiceAiOptions> options = Options.Create(new CustomerServiceAiOptions());
        return new CustomerServiceAiReplyDraftingService(
            http.Object,
            options,
            NullLogger<CustomerServiceAiReplyDraftingService>.Instance);
    }
}
