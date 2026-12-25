using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.CustomerService;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class CustomerServiceAiContextLookupServiceTests
{
    [Fact]
    public async Task BuildContextCardAsync_UnlinkedClient_MentionsMissingSubscriber()
    {
        await using ApplicationDbContext db = CreateDb();
        Mock<IClientListQueryService> live = new(MockBehavior.Strict);
        CustomerServiceAiContextLookupService sut = new(
            db,
            live.Object,
            NullLogger<CustomerServiceAiContextLookupService>.Instance);

        CustomerServiceConversation conv = new()
        {
            Id = 7,
            NetworkId = 1,
            Channel = CustomerServiceChannel.WhatsApp,
            ContactPhone = "0999"
        };

        string card = await sut.BuildContextCardAsync(conv);

        Assert.Contains("محادثة #7", card);
        Assert.Contains("لم يُربط مشترك بعد", card);
        Assert.Contains("0999", card);
        live.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task LoadRecentHistoryAsync_EmptyConversation_ReturnsEmpty()
    {
        await using ApplicationDbContext db = CreateDb();
        Mock<IClientListQueryService> live = new(MockBehavior.Strict);
        CustomerServiceAiContextLookupService sut = new(
            db,
            live.Object,
            NullLogger<CustomerServiceAiContextLookupService>.Instance);

        List<(string Role, string Content)> history = await sut.LoadRecentHistoryAsync(999);

        Assert.Empty(history);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
