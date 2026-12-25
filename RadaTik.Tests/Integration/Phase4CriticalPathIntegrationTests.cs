using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.CollectionPoint;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Integration;

/// <summary>اختبارات تكامل للمسارات الحرجة بعد استخراج Domain (مرحلة 4).</summary>
public sealed class Phase4CriticalPathIntegrationTests
{
    [Fact]
    public async Task Provision_WhenPricingMissingForExtraServer_ReturnsPricingNotConfigured()
    {
        await using ApplicationDbContext db = CreateDb();
        SeedCompanyWithActiveServer(db, balance: 50_000m);
        await db.SaveChangesAsync();

        MikroTikServerProvisionService sut = new(db, Mock.Of<IUsageBasedSubscriptionChargeService>());
        MikroTikServerCreateResult result = await sut.CreateAsync(new MikroTikServerCreateCommand
        {
            ActorUserId = "u1",
            SelectedNetworkId = 1,
            Server = new MikroTikServer
            {
                Name = "extra",
                Host = "extra.host",
                Port = 8729,
                User = "admin",
                Pass = "pass",
                IsActive = true
            }
        });

        Assert.False(result.Success);
        Assert.True(result.PricingNotConfigured);
        Assert.Equal(AppMessages.PricingNotConfigured, result.ErrorMessage);
    }

    [Fact]
    public async Task Provision_WhenBalanceTooLow_ReturnsInsufficientBalance()
    {
        await using ApplicationDbContext db = CreateDb();
        SeedCompanyWithActiveServer(db, balance: 100m);
        SeedServerPricing(db, oneTimeSyp: 5000m);
        await db.SaveChangesAsync();

        MikroTikServerProvisionService sut = new(db, Mock.Of<IUsageBasedSubscriptionChargeService>());
        MikroTikServerCreateResult result = await sut.CreateAsync(new MikroTikServerCreateCommand
        {
            ActorUserId = "u1",
            SelectedNetworkId = 1,
            Server = new MikroTikServer
            {
                Name = "extra",
                Host = "extra.host",
                Port = 8729,
                User = "admin",
                Pass = "pass",
                IsActive = true
            }
        });

        Assert.False(result.Success);
        Assert.True(result.InsufficientBalance);
        Assert.Equal(AppMessages.InsufficientBalance, result.ErrorMessage);
    }

    [Fact]
    public async Task TopUpApproval_MissingReceipt_FailsBeforeMutation()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Users.Add(new ApplicationUser { Id = "cp1", UserName = "cp1" });
        db.CollectionPointAccounts.Add(new CollectionPointAccount
        {
            Id = 1,
            UserId = "cp1",
            Balance = 0m,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        });
        db.CollectionPointTopUpRequests.Add(new CollectionPointTopUpRequest
        {
            Id = 7,
            CollectionPointAccountId = 1,
            Amount = 2500m,
            Status = CollectionPointTopUpStatus.Pending,
            RequestTargetType = CollectionPointTopUpTarget.SystemAdmin,
            RequestedAt = DateTime.Now,
            ReferenceNumber = null,
            ReceiptImagePath = null
        });
        await db.SaveChangesAsync();

        CollectionPointTopUpApprovalService sut =
            new(db, NullLogger<CollectionPointTopUpApprovalService>.Instance);

        CollectionPointTopUpApprovalResult result =
            await sut.ApproveSystemAdminAsync(7, "sysadmin");

        Assert.False(result.Success);
        Assert.Contains("الإيصال", result.ErrorMessage);
        Assert.Equal(0m, db.CollectionPointAccounts.Single().Balance);
        Assert.Equal(CollectionPointTopUpStatus.Pending, db.CollectionPointTopUpRequests.Single().Status);
    }

    [Fact]
    public async Task TopUpReject_WrongTarget_DoesNotMutate()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Users.Add(new ApplicationUser { Id = "cp1", UserName = "cp1" });
        db.CollectionPointAccounts.Add(new CollectionPointAccount
        {
            Id = 1,
            UserId = "cp1",
            Balance = 10m,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        });
        db.CollectionPointTopUpRequests.Add(new CollectionPointTopUpRequest
        {
            Id = 8,
            CollectionPointAccountId = 1,
            Amount = 1000m,
            Status = CollectionPointTopUpStatus.Pending,
            RequestTargetType = CollectionPointTopUpTarget.CompanyManager,
            RequestedAt = DateTime.Now,
            ReferenceNumber = "R",
            ReceiptImagePath = "/r.png"
        });
        await db.SaveChangesAsync();

        CollectionPointTopUpApprovalService sut =
            new(db, NullLogger<CollectionPointTopUpApprovalService>.Instance);

        CollectionPointTopUpApprovalResult result =
            await sut.RejectSystemAdminAsync(8, "sysadmin");

        Assert.False(result.Success);
        Assert.Contains("مدير الشركة", result.ErrorMessage);
        Assert.Equal(CollectionPointTopUpStatus.Pending, db.CollectionPointTopUpRequests.Single().Status);
    }

    private static void SeedCompanyWithActiveServer(ApplicationDbContext db, decimal balance)
    {
        db.Networks.Add(new Network
        {
            Id = 1,
            Name = "Company",
            Balance = balance,
            ParentNetworkId = null
        });
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 1,
            Name = "primary",
            Host = "primary.host",
            Port = 8728,
            User = "admin",
            Pass = "pass",
            NetworkId = 1,
            IsActive = true,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        });
    }

    private static void SeedServerPricing(ApplicationDbContext db, decimal oneTimeSyp)
    {
        db.FeaturePricings.Add(new FeaturePricing
        {
            FeatureKey = FeatureKeys.MikroTikServers,
            BillingPeriod = PricingBillingPeriod.OneTime,
            ChargeUnit = PricingChargeUnit.PerServer,
            AmountSYP = oneTimeSyp,
            IsActive = true,
            UpdatedAt = DateTime.Now
        });
        db.FeaturePricings.Add(new FeaturePricing
        {
            FeatureKey = FeatureKeys.MikroTikServers,
            BillingPeriod = PricingBillingPeriod.Monthly,
            ChargeUnit = PricingChargeUnit.PerServer,
            AmountSYP = 1000m,
            IsActive = true,
            UpdatedAt = DateTime.Now
        });
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
