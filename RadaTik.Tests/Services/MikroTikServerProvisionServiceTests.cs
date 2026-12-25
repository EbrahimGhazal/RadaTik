using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class MikroTikServerProvisionServiceTests
{
    [Fact]
    public async Task GetRenewalSummaryAsync_WithoutPricing_ReturnsDefaults()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 3, Name = "Co", Balance = 0 });
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 1,
            Name = "s",
            Host = "h",
            Port = 8728,
            User = "a",
            Pass = "p",
            NetworkId = 3,
            IsActive = true,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        });
        await db.SaveChangesAsync();

        MikroTikServerProvisionService sut = new(db, new Mock<IUsageBasedSubscriptionChargeService>().Object);
        MikroTikServerRenewalSummary summary = await sut.GetRenewalSummaryAsync(3);

        Assert.False(summary.HasPricing);
        Assert.Equal(1, summary.ActiveServers);
        Assert.Equal(0, summary.AdditionalServers);
        Assert.Equal(0m, summary.EstimatedAmountSyp);
    }

    [Fact]
    public async Task CreateAsync_DuplicateHostPort_Fails()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 3, Name = "Co", Balance = 1000, ParentNetworkId = null });
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 1,
            Name = "existing",
            Host = "dup.host",
            Port = 8728,
            User = "a",
            Pass = "p",
            NetworkId = 3,
            IsActive = true,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        });
        await db.SaveChangesAsync();

        MikroTikServerProvisionService sut = new(db, new Mock<IUsageBasedSubscriptionChargeService>().Object);
        MikroTikServerCreateResult result = await sut.CreateAsync(new MikroTikServerCreateCommand
        {
            ActorUserId = "u1",
            SelectedNetworkId = 3,
            Server = new MikroTikServer
            {
                Name = "new",
                Host = "dup.host",
                Port = 8728,
                User = "a",
                Pass = "p",
                IsActive = true
            }
        });

        Assert.False(result.Success);
        Assert.True(result.DuplicateEndpoint);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
