using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.CollectionPoint;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class CollectionPointTopUpApprovalServiceTests
{
    [Fact]
    public async Task ApproveSystemAdminAsync_MissingRequest_ReturnsNotFound()
    {
        await using ApplicationDbContext db = CreateDb();
        CollectionPointTopUpApprovalService sut = new(db, NullLogger<CollectionPointTopUpApprovalService>.Instance);

        CollectionPointTopUpApprovalResult result =
            await sut.ApproveSystemAdminAsync(99, "admin");

        Assert.True(result.NotFound);
        Assert.False(result.Success);
    }

    [Fact]
    public async Task RejectSystemAdminAsync_NonPending_ReturnsInfo()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Users.Add(new ApplicationUser { Id = "u1", UserName = "cp1" });
        db.CollectionPointAccounts.Add(new CollectionPointAccount
        {
            Id = 1,
            UserId = "u1",
            Balance = 0,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        });
        db.CollectionPointTopUpRequests.Add(new CollectionPointTopUpRequest
        {
            Id = 5,
            CollectionPointAccountId = 1,
            Amount = 1000,
            Status = CollectionPointTopUpStatus.Approved,
            RequestTargetType = CollectionPointTopUpTarget.SystemAdmin,
            RequestedAt = DateTime.Now,
            ReferenceNumber = "R1",
            ReceiptImagePath = "/x.png"
        });
        await db.SaveChangesAsync();

        CollectionPointTopUpApprovalService sut = new(db, NullLogger<CollectionPointTopUpApprovalService>.Instance);
        CollectionPointTopUpApprovalResult result =
            await sut.RejectSystemAdminAsync(5, "admin");

        Assert.False(result.Success);
        Assert.Equal("الطلب لم يعد معلّقاً.", result.InfoMessage);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
