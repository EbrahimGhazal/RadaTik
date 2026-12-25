using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Models;
using RadaTik.Services.ClientPortal;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientPortalNotificationServiceTests
{
    [Fact]
    public async Task GetUnreadCountAsync_CountsOnlyUnreadForUser()
    {
        await using ApplicationDbContext db = CreateDb();
        db.UserNotifications.AddRange(
            Note(1, "u1", false, NotificationType.SubscriptionExpiring),
            Note(2, "u1", true, NotificationType.PriceOfferAvailable),
            Note(3, "u2", false, NotificationType.SubscriptionExpiring));
        await db.SaveChangesAsync();

        ClientPortalNotificationService sut = new(db);
        int count = await sut.GetUnreadCountAsync("u1");

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task ListAsync_UnreadOnly_FiltersAndOrdersNewestFirst()
    {
        await using ApplicationDbContext db = CreateDb();
        db.UserNotifications.AddRange(
            Note(1, "u1", false, NotificationType.SubscriptionExpiring, DateTime.UtcNow.AddMinutes(-10)),
            Note(2, "u1", true, NotificationType.PriceOfferAvailable, DateTime.UtcNow.AddMinutes(-5)),
            Note(3, "u1", false, NotificationType.PriceOfferAvailable, DateTime.UtcNow.AddMinutes(-1)));
        await db.SaveChangesAsync();

        ClientPortalNotificationService sut = new(db);
        IReadOnlyList<UserNotification> items = await sut.ListAsync("u1", unreadOnly: true);

        Assert.Equal(2, items.Count);
        Assert.Equal(3, items[0].Id);
        Assert.Equal(1, items[1].Id);
    }

    [Fact]
    public async Task OpenAsync_MarksRead_AndResolvesRenewTarget()
    {
        await using ApplicationDbContext db = CreateDb();
        db.UserNotifications.Add(Note(10, "u1", false, NotificationType.SubscriptionExpiring));
        await db.SaveChangesAsync();

        ClientPortalNotificationService sut = new(db);
        ServiceResult<ClientPortalNotificationOpenResult> result = await sut.OpenAsync("u1", 10);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.True(result.Value!.Notification.IsRead);
        Assert.Equal("RenewSubscription", result.Value.Target.Action);
        Assert.Null(result.Value.Target.Id);
        Assert.Equal(0, await sut.GetUnreadCountAsync("u1"));
    }

    [Fact]
    public async Task OpenAsync_MaintenanceInvoice_WithExistingId_IncludesRouteId()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MaintenanceInvoices.Add(new MaintenanceInvoice
        {
            Id = 55,
            MaintenanceRequestId = 1,
            ClientId = 1,
            NetworkId = 1,
            IssuedByUserId = "tech",
            FaultExplanation = "f",
            FixExplanation = "x",
            ServiceBasePrice = 10m,
            GrossAmount = 10m,
            CommissionMode = MaintenanceCommissionMode.Fixed,
            CommissionValue = 1m,
            CommissionAmount = 1m,
            NetAmountToCompany = 9m,
            Status = MaintenanceInvoiceStatus.Pending,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        });
        db.UserNotifications.Add(Note(
            11,
            "u1",
            false,
            NotificationType.MaintenanceInvoiceIssued,
            key: "invoice:55"));
        await db.SaveChangesAsync();

        ClientPortalNotificationService sut = new(db);
        ServiceResult<ClientPortalNotificationOpenResult> result = await sut.OpenAsync("u1", 11);

        Assert.True(result.IsSuccess);
        Assert.Equal("MaintenanceInvoices", result.Value!.Target.Action);
        Assert.Equal(55, result.Value.Target.Id);
    }

    [Fact]
    public async Task OpenAsync_MissingNotification_Fails()
    {
        await using ApplicationDbContext db = CreateDb();
        ClientPortalNotificationService sut = new(db);

        ServiceResult<ClientPortalNotificationOpenResult> result = await sut.OpenAsync("u1", 99);

        Assert.False(result.IsSuccess);
        Assert.Contains("الإشعار", result.ErrorMessage ?? "");
    }

    private static UserNotification Note(
        int id,
        string userId,
        bool isRead,
        NotificationType type,
        DateTime? createdAt = null,
        string? key = null) =>
        new()
        {
            Id = id,
            UserId = userId,
            Key = key ?? $"k{id}",
            Title = $"t{id}",
            Message = "m",
            Type = type,
            IsRead = isRead,
            CreatedAt = createdAt ?? DateTime.UtcNow.AddMinutes(-id)
        };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
