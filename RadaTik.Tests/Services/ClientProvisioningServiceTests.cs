using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.Approvals;
using RadaTik.Services.MikroTik;
using RadaTik.Services.Clients;
using RadaTik.Services.Payments;
using RadaTik.Services.PriceOffers;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientProvisioningServiceTests
{
    [Fact]
    public async Task DeleteClientAsync_WithInstallationInvoice_RemovesInvoiceThenClient()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(MinimalClient(7, "del-me", 2, 9));
        db.SubscriberInstallationInvoices.Add(new SubscriberInstallationInvoice
        {
            Id = 100,
            ClientId = 7,
            NetworkId = 2,
            CompanyName = "Co",
            ClientName = "del-me",
            ReceiverMode = SubscriberReceiverMode.Private,
            Kind = SubscriberInstallationInvoiceKind.InitialSetup,
            Status = SubscriberInstallationInvoiceStatus.Draft,
            CreatedByUserId = "u1",
            TotalAmount = 10,
            RemainingAmount = 10
        });
        db.SubscriberInstallationInvoiceItems.Add(new SubscriberInstallationInvoiceItem
        {
            Id = 1,
            SubscriberInstallationInvoiceId = 100,
            ItemName = "كابل",
            Quantity = 1,
            UnitPrice = 10,
            LineTotal = 10
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.DeletePPPoEUser("del-me", 9)).ReturnsAsync(true);

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        ClientOperationOutcome outcome = await sut.DeleteClientAsync(7, 2);

        Assert.True(outcome.IsSuccess);
        Assert.Empty(await db.Clients.ToListAsync());
        Assert.Empty(await db.SubscriberInstallationInvoices.ToListAsync());
        Assert.Empty(await db.SubscriberInstallationInvoiceItems.ToListAsync());
    }

    [Fact]
    public async Task DeleteClientAsync_RemovesClientAndCallsMikroTik()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(MinimalClient(17, "plain-del", 2, 9));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.DeletePPPoEUser("plain-del", 9)).ReturnsAsync(true);

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        ClientOperationOutcome outcome = await sut.DeleteClientAsync(17, 2);

        Assert.True(outcome.IsSuccess);
        Assert.Empty(await db.Clients.ToListAsync());
        mikroTik.Verify(m => m.DeletePPPoEUser("plain-del", 9), Times.Once);
    }

    [Fact]
    public async Task DeleteClientAsync_WhenMikroTikUnreachable_StillDeletesFromDatabase()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(MinimalClient(8, "gone", 2, 9));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.DeletePPPoEUser("gone", 9))
            .ThrowsAsync(new InvalidOperationException("فشل الاتصال بالخادم 10.0.0.1 بعد 3 محاولات"));

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        ClientOperationOutcome outcome = await sut.DeleteClientAsync(8, 2);

        Assert.True(outcome.IsSuccess);
        Assert.Contains("MikroTik", outcome.SuccessMessage);
        Assert.Empty(await db.Clients.ToListAsync());
    }

    [Fact]
    public async Task DeleteClientAsync_WhenLastDuplicateRemoved_ClearsFlagOnRemainingClient()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(MinimalClient(1, "same-user", 2, 9, isCrossServerDuplicate: true));
        db.Clients.Add(MinimalClient(2, "same-user", 2, 10, isCrossServerDuplicate: true));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.DeletePPPoEUser("same-user", 10)).ReturnsAsync(true);

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        ClientOperationOutcome outcome = await sut.DeleteClientAsync(2, 2);

        Assert.True(outcome.IsSuccess);
        Client remaining = Assert.Single(await db.Clients.ToListAsync());
        Assert.Equal(1, remaining.Id);
        Assert.False(remaining.IsCrossServerDuplicate);
    }

    [Fact]
    public async Task DeleteClientAsync_WhenOtherDuplicatesRemain_KeepsFlag()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(MinimalClient(1, "same-user", 2, 9, isCrossServerDuplicate: true));
        db.Clients.Add(MinimalClient(2, "same-user", 2, 10, isCrossServerDuplicate: true));
        db.Clients.Add(MinimalClient(3, "same-user", 2, 11, isCrossServerDuplicate: true));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.DeletePPPoEUser("same-user", 11)).ReturnsAsync(true);

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        ClientOperationOutcome outcome = await sut.DeleteClientAsync(3, 2);

        Assert.True(outcome.IsSuccess);
        List<Client> remaining = await db.Clients.OrderBy(c => c.Id).ToListAsync();
        Assert.Equal(2, remaining.Count);
        Assert.All(remaining, c => Assert.True(c.IsCrossServerDuplicate));
    }

    [Fact]
    public async Task BulkDeleteSelectedAsync_NoSelection_ReturnsFail()
    {
        await using ApplicationDbContext db = CreateDb();
        ClientProvisioningService sut = CreateSut(db, Mock.Of<IMikroTikPppoeUserService>());

        BulkDeleteClientsResult result = await sut.BulkDeleteSelectedAsync(2, Array.Empty<int>());

        Assert.False(result.Success);
        Assert.Contains("تحديد", result.Message);
    }

    [Fact]
    public async Task BulkDeleteSelectedAsync_DeletesFromDatabaseAndMikroTik()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(MinimalClient(11, "sel-a", 2, 9));
        db.Clients.Add(MinimalClient(12, "sel-b", 2, 9));
        db.Clients.Add(MinimalClient(13, "keep-me", 2, 9));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.DeletePPPoEUsersFromServerAsync(
                9,
                It.Is<IReadOnlyList<string>>(names =>
                    names.Count == 2
                    && names.Contains("sel-a")
                    && names.Contains("sel-b")),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BulkDeletePppoeUsersResult
            {
                Success = true,
                DeletedCount = 2,
                Message = "ok"
            });

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        BulkDeleteClientsResult result = await sut.BulkDeleteSelectedAsync(2, new[] { 11, 12 });

        Assert.True(result.Success);
        Assert.Equal(2, result.DeletedCount);
        Assert.Equal(0, result.FailedCount);
        Assert.Single(await db.Clients.ToListAsync());
        Assert.Equal("keep-me", (await db.Clients.SingleAsync()).UserName);
        mikroTik.Verify(m => m.DeletePPPoEUsersFromServerAsync(
            9,
            It.IsAny<IReadOnlyList<string>>(),
            It.IsAny<CancellationToken>()), Times.Once);
        mikroTik.Verify(m => m.DeletePPPoEUser(It.IsAny<string>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task BulkDeleteSelectedAsync_CapsTo25PerRequest()
    {
        await using ApplicationDbContext db = CreateDb();
        for (int i = 1; i <= 30; i++)
        {
            db.Clients.Add(MinimalClient(i, $"u{i}", 2, 9));
        }

        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.DeletePPPoEUsersFromServerAsync(
                9,
                It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BulkDeletePppoeUsersResult { Success = true, DeletedCount = 25 });

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        int[] ids = Enumerable.Range(1, 30).ToArray();
        BulkDeleteClientsResult result = await sut.BulkDeleteSelectedAsync(2, ids);

        Assert.True(result.Success);
        Assert.Equal(25, result.RequestedCount);
        Assert.Equal(25, result.DeletedCount);
        Assert.Equal(5, await db.Clients.CountAsync());
    }

    [Fact]
    public async Task BulkDeleteSelectedAsync_WhenMikroTikFails_StillDeletesFromDatabase()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(MinimalClient(21, "warn-a", 2, 9));
        db.Clients.Add(MinimalClient(22, "warn-b", 2, 9));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.DeletePPPoEUsersFromServerAsync(
                9,
                It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(BulkDeletePppoeUsersResult.Fail("السيرفر غير متاح"));

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        BulkDeleteClientsResult result = await sut.BulkDeleteSelectedAsync(2, new[] { 21, 22 });

        Assert.True(result.Success);
        Assert.Equal(2, result.DeletedCount);
        Assert.True(result.MikroTikWarningCount >= 2);
        Assert.Empty(await db.Clients.ToListAsync());
    }

    [Fact]
    public async Task BulkDeleteSelectedAsync_PartialServerSelection_TrimsPresenceKeepsClient()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(MinimalClient(31, "multi-user", 2, 9));
        await db.SaveChangesAsync();
        db.ClientServerPresences.Add(new ClientServerPresence
        {
            ClientId = 31,
            MikroTikServerId = 9,
            Role = ClientServerPresenceRole.Primary
        });
        db.ClientServerPresences.Add(new ClientServerPresence
        {
            ClientId = 31,
            MikroTikServerId = 10,
            Role = ClientServerPresenceRole.Standby
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.DeletePPPoEUsersFromServerAsync(
                10,
                It.Is<IReadOnlyList<string>>(names => names.Count == 1 && names.Contains("multi-user")),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BulkDeletePppoeUsersResult { Success = true, DeletedCount = 1 });

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        Dictionary<int, IReadOnlyList<int>> selection = new()
        {
            [31] = new[] { 10 }
        };

        BulkDeleteClientsResult result = await sut.BulkDeleteSelectedAsync(2, new[] { 31 }, selection);

        Assert.True(result.Success);
        Assert.Equal(0, result.DeletedCount);
        Assert.Equal(1, result.PresenceTrimmedCount);
        Client remaining = Assert.Single(await db.Clients.ToListAsync());
        Assert.Equal(9, remaining.MikroTikServerId);
        Assert.Equal(1, await db.ClientServerPresences.CountAsync(p => p.ClientId == 31));
        Assert.Equal(9, (await db.ClientServerPresences.SingleAsync(p => p.ClientId == 31)).MikroTikServerId);
        mikroTik.Verify(m => m.DeletePPPoEUsersFromServerAsync(
            10,
            It.IsAny<IReadOnlyList<string>>(),
            It.IsAny<CancellationToken>()), Times.Once);
        mikroTik.Verify(m => m.DeletePPPoEUsersFromServerAsync(
            9,
            It.IsAny<IReadOnlyList<string>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteClientAsync_UnknownClient_ReturnsNotFound()
    {
        await using ApplicationDbContext db = CreateDb();
        ClientProvisioningService sut = CreateSut(db, Mock.Of<IMikroTikPppoeUserService>());

        ClientOperationOutcome outcome = await sut.DeleteClientAsync(99, 2);

        Assert.True(outcome.NotFound);
    }

    [Fact]
    public async Task UpdateClientAsync_Employee_SubmitsApprovalRequest()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Clients.Add(MinimalClient(5, "u5", 2, 1));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        Mock<IEmployeeServiceApprovalRequestService> approvals = new(MockBehavior.Strict);
        approvals
            .Setup(a => a.CreatePendingAsync(2, "emp-1", FeatureKeys.Clients, It.IsAny<string>(), 0m, It.IsAny<CancellationToken>()))
            .ReturnsAsync(42);

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object, approvals.Object);
        Client submitted = new()
        {
            Id = 5,
            Name = "New Name",
            UserName = "u5-new",
            ProfileId = 1
        };

        ClientEditOutcome outcome = await sut.UpdateClientAsync(new ClientEditRequest
        {
            ClientId = 5,
            SubmittedClient = submitted,
            NetworkId = 2,
            ActorUserId = "emp-1",
            IsEmployee = true
        });

        Assert.Equal(ClientEditStatus.EmployeePendingApproval, outcome.Status);
        approvals.VerifyAll();
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UpdateClientAsync_AdminWithoutMikroTikFlag_SavesDatabaseOnly()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Profiles.Add(new Profile { Id = 1, Name = "10M", NetworkId = 2 });
        db.Clients.Add(MinimalClient(5, "keep-user", 2, 9));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        Client submitted = new()
        {
            Id = 5,
            Name = "اسم جديد",
            UserName = "hacked-user",
            Password = "new-pass",
            ProfileId = 1,
            PhoneNumber = "0999999999",
            IsActive = false
        };

        ClientEditOutcome outcome = await sut.UpdateClientAsync(new ClientEditRequest
        {
            ClientId = 5,
            SubmittedClient = submitted,
            NetworkId = 2,
            ActorUserId = "admin-1",
            IsEmployee = false,
            ApplyMikroTikChanges = false
        });

        Assert.Equal(ClientEditStatus.Success, outcome.Status);
        Assert.Contains("دون تغيير إعدادات MikroTik", outcome.Message);
        Client saved = await db.Clients.SingleAsync(c => c.Id == 5);
        Assert.Equal("اسم جديد", saved.Name);
        Assert.Equal("keep-user", saved.UserName);
        Assert.Equal("pass", saved.Password);
        Assert.True(saved.IsActive);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UpdateClientAsync_AdminEdit_DoesNotClearRenewalOrSubscriptionDates()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Profiles.Add(new Profile { Id = 1, Name = "10M", NetworkId = 2, MikroTikServerId = 9, IsActive = true, IsVisibleToSubscriber = true });
        DateTime lastRenewal = new(2026, 3, 1);
        DateTime serviceStart = new(2025, 1, 15);
        DateTime expiration = new(2026, 4, 1);
        Client existing = MinimalClient(5, "keep-user", 2, 9);
        existing.LastRenewalDate = lastRenewal;
        existing.ServiceStartDate = serviceStart;
        existing.AccountExpirationDate = expiration;
        db.Clients.Add(existing);
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.UpdatePPPoEUser(It.IsAny<Client>())).ReturnsAsync(true);
        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);

        // محاكاة POST من نموذج التعديل: تواريخ الاشتراك/التجديد غير مُرسلة → null
        ClientEditOutcome outcome = await sut.UpdateClientAsync(new ClientEditRequest
        {
            ClientId = 5,
            SubmittedClient = new Client
            {
                Id = 5,
                Name = "اسم بعد التعديل",
                UserName = "keep-user",
                ProfileId = 1,
                PhoneNumber = "0999999999",
                MikroTikServerId = 9,
                IsActive = true
            },
            NetworkId = 2,
            ActorUserId = "admin-1",
            IsEmployee = false,
            ApplyMikroTikChanges = true
        });

        Assert.Equal(ClientEditStatus.Success, outcome.Status);
        Client saved = await db.Clients.SingleAsync(c => c.Id == 5);
        Assert.Equal("اسم بعد التعديل", saved.Name);
        Assert.Equal(lastRenewal, saved.LastRenewalDate);
        Assert.Equal(serviceStart, saved.ServiceStartDate);
        Assert.Equal(expiration, saved.AccountExpirationDate);
    }

    [Fact]
    public async Task UpdateClientAsync_AdminWithMikroTikFlag_PushesToMikroTik()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Profiles.Add(new Profile { Id = 1, Name = "10M", NetworkId = 2, MikroTikServerId = 9, IsActive = true, IsVisibleToSubscriber = true });
        db.Clients.Add(MinimalClient(5, "keep-user", 2, 9));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.UpdatePPPoEUser(It.IsAny<Client>())).ReturnsAsync(true);

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        Client submitted = new()
        {
            Id = 5,
            Name = "اسم جديد",
            UserName = "keep-user",
            Password = "new-pass",
            ProfileId = 1,
            PhoneNumber = "0999999999",
            MikroTikServerId = 9,
            IsActive = true
        };

        ClientEditOutcome outcome = await sut.UpdateClientAsync(new ClientEditRequest
        {
            ClientId = 5,
            SubmittedClient = submitted,
            NetworkId = 2,
            ActorUserId = "admin-1",
            IsEmployee = false,
            ApplyMikroTikChanges = true
        });

        Assert.Equal(ClientEditStatus.Success, outcome.Status);
        Assert.Contains("المايكروتك", outcome.Message);
        Client saved = await db.Clients.SingleAsync(c => c.Id == 5);
        Assert.Equal("اسم جديد", saved.Name);
        Assert.Equal("new-pass", saved.Password);
        mikroTik.Verify(m => m.UpdatePPPoEUser(It.Is<Client>(c => c.Id == 5 && c.Password == "new-pass")), Times.Once);
    }

    [Fact]
    public async Task UpdateClientAsync_AdminMikroTikFailure_ReturnsRouterConnectionReason()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Profiles.Add(new Profile { Id = 1, Name = "10M", NetworkId = 2, MikroTikServerId = 9, IsActive = true, IsVisibleToSubscriber = true });
        db.Clients.Add(MinimalClient(5, "keep-user", 2, 9));
        await db.SaveChangesAsync();

        var timeout = new TimeoutException("تعذر فتح منفذ TCP إلى sg-11.hostddns.us:58980 خلال 12000ms.");
        var connect = new InvalidOperationException(
            "فشل الاتصال بالخادم sg-11.hostddns.us:58980 بعد 2 محاولات (تحقق من API/الجدار الناري).",
            timeout);

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.UpdatePPPoEUser(It.IsAny<Client>())).ThrowsAsync(connect);
        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);

        ClientEditOutcome outcome = await sut.UpdateClientAsync(new ClientEditRequest
        {
            ClientId = 5,
            SubmittedClient = new Client
            {
                Id = 5,
                Name = "اسم بعد فشل المايكروتك",
                UserName = "keep-user",
                ProfileId = 1,
                PhoneNumber = "0999999999",
                MikroTikServerId = 9,
                IsActive = true
            },
            NetworkId = 2,
            ActorUserId = "admin-1",
            IsEmployee = false,
            ApplyMikroTikChanges = true
        });

        Assert.Equal(ClientEditStatus.Failed, outcome.Status);
        Assert.Contains("sg-11.hostddns.us:58980", outcome.Message);
        Assert.Contains("تعذر فتح منفذ TCP", outcome.Message);
        db.ChangeTracker.Clear();
        Assert.Equal("keep-user", (await db.Clients.SingleAsync(c => c.Id == 5)).Name);
    }

    [Fact]
    public async Task UpdateClientAsync_AdminMikroTikEdit_AppliesUsernameCaseChange()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Profiles.Add(new Profile { Id = 1, Name = "10M", NetworkId = 2, MikroTikServerId = 9, IsActive = true, IsVisibleToSubscriber = true });
        db.Clients.Add(MinimalClient(5, "Ali_Breack@Skybeam.sy", 2, 9));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.UpdatePPPoEUserWithOriginalUsername(
                It.Is<Client>(c => c.UserName == "ali_breack@skyBeam.sy"),
                "Ali_Breack@Skybeam.sy"))
            .ReturnsAsync(true);
        mikroTik.Setup(m => m.DisconnectActiveUser(9, "Ali_Breack@Skybeam.sy")).ReturnsAsync(true);

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        ClientEditOutcome outcome = await sut.UpdateClientAsync(new ClientEditRequest
        {
            ClientId = 5,
            SubmittedClient = new Client
            {
                Id = 5,
                Name = "اسم بعد التعديل",
                UserName = "ali_breack@skyBeam.sy",
                ProfileId = 1,
                PhoneNumber = "0999999999",
                MikroTikServerId = 9,
                IsActive = true
            },
            NetworkId = 2,
            ActorUserId = "admin-1",
            IsEmployee = false,
            ApplyMikroTikChanges = true
        });

        Assert.Equal(ClientEditStatus.Success, outcome.Status);
        db.ChangeTracker.Clear();
        Assert.Equal("ali_breack@skyBeam.sy", (await db.Clients.SingleAsync(c => c.Id == 5)).UserName);
        mikroTik.Verify(
            m => m.UpdatePPPoEUserWithOriginalUsername(
                It.Is<Client>(c => c.UserName == "ali_breack@skyBeam.sy"),
                "Ali_Breack@Skybeam.sy"),
            Times.Once);
        mikroTik.Verify(m => m.UpdatePPPoEUser(It.IsAny<Client>()), Times.Never);
    }

    [Fact]
    public async Task UpdateClientAsync_AdminProfileChange_PushesProfileAndDisconnectsActiveSession()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Profiles.AddRange(
            new Profile { Id = 1, Name = "10M", NetworkId = 2, MikroTikServerId = 9, IsActive = true, IsVisibleToSubscriber = true },
            new Profile { Id = 2, Name = "20M", NetworkId = 2, MikroTikServerId = 9, IsActive = true, IsVisibleToSubscriber = true });
        db.Clients.Add(MinimalClient(5, "keep-user", 2, 9));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.UpdatePPPoEUser(It.IsAny<Client>())).ReturnsAsync(true);
        mikroTik.Setup(m => m.DisconnectActiveUser(9, "keep-user")).ReturnsAsync(true);

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);
        ClientEditOutcome outcome = await sut.UpdateClientAsync(new ClientEditRequest
        {
            ClientId = 5,
            SubmittedClient = new Client
            {
                Id = 5,
                Name = "keep-user",
                UserName = "keep-user",
                ProfileId = 2,
                PhoneNumber = "0999999999",
                MikroTikServerId = 9,
                IsActive = true
            },
            NetworkId = 2,
            ActorUserId = "admin-1",
            IsEmployee = false,
            ApplyMikroTikChanges = true
        });

        Assert.Equal(ClientEditStatus.Success, outcome.Status);
        Client saved = await db.Clients.SingleAsync(c => c.Id == 5);
        Assert.Equal(2, saved.ProfileId);
        Assert.Equal("20M", saved.ProfileName);
        mikroTik.Verify(
            m => m.UpdatePPPoEUser(It.Is<Client>(c => c.Id == 5 && c.ProfileId == 2 && c.ProfileName == "20M")),
            Times.Once);
        mikroTik.Verify(m => m.DisconnectActiveUser(9, "keep-user"), Times.Once);
    }

    [Fact]
    public async Task UpdateClientAsync_AdminMikroTikEdit_RejectsHiddenOrForeignServerSpeed()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Profiles.AddRange(
            new Profile { Id = 1, Name = "10M", NetworkId = 2, MikroTikServerId = 9, IsActive = true, IsVisibleToSubscriber = true },
            new Profile { Id = 2, Name = "Hidden", NetworkId = 2, MikroTikServerId = 9, IsActive = true, IsVisibleToSubscriber = false },
            new Profile { Id = 3, Name = "OtherTower", NetworkId = 2, MikroTikServerId = 8, IsActive = true, IsVisibleToSubscriber = true });
        db.Clients.Add(MinimalClient(5, "keep-user", 2, 9));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientProvisioningService sut = CreateSut(db, mikroTik.Object);

        ClientEditOutcome hidden = await sut.UpdateClientAsync(new ClientEditRequest
        {
            ClientId = 5,
            SubmittedClient = new Client
            {
                Id = 5,
                Name = "keep-user",
                UserName = "keep-user",
                ProfileId = 2,
                PhoneNumber = "0999999999",
                MikroTikServerId = 9,
                IsActive = true
            },
            NetworkId = 2,
            ActorUserId = "admin-1",
            IsEmployee = false,
            ApplyMikroTikChanges = true
        });
        Assert.Equal(ClientEditStatus.Failed, hidden.Status);

        ClientEditOutcome foreign = await sut.UpdateClientAsync(new ClientEditRequest
        {
            ClientId = 5,
            SubmittedClient = new Client
            {
                Id = 5,
                Name = "keep-user",
                UserName = "keep-user",
                ProfileId = 3,
                PhoneNumber = "0999999999",
                MikroTikServerId = 9,
                IsActive = true
            },
            NetworkId = 2,
            ActorUserId = "admin-1",
            IsEmployee = false,
            ApplyMikroTikChanges = true
        });
        Assert.Equal(ClientEditStatus.Failed, foreign.Status);
        Assert.Equal(1, (await db.Clients.SingleAsync(c => c.Id == 5)).ProfileId);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UpdateClientAsync_Employee_CannotChangeMikroTikUsernameOrPassword()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Clients.Add(MinimalClient(5, "u5", 2, 1));
        await db.SaveChangesAsync();

        string? capturedNotes = null;
        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        Mock<IEmployeeServiceApprovalRequestService> approvals = new(MockBehavior.Strict);
        approvals
            .Setup(a => a.CreatePendingAsync(2, "emp-1", FeatureKeys.Clients, It.IsAny<string>(), 0m, It.IsAny<CancellationToken>()))
            .Callback<int, string, string, string, decimal, CancellationToken>((_, _, _, notes, _, _) => capturedNotes = notes)
            .ReturnsAsync(42);

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object, approvals.Object);
        ClientEditOutcome outcome = await sut.UpdateClientAsync(new ClientEditRequest
        {
            ClientId = 5,
            SubmittedClient = new Client
            {
                Id = 5,
                Name = "اسم شخصي",
                UserName = "hacked-mt-user",
                Password = "hacked-mt-pass",
                ProfileId = 1,
                PhoneNumber = "0911111111"
            },
            NetworkId = 2,
            ActorUserId = "emp-1",
            IsEmployee = true
        });

        Assert.Equal(ClientEditStatus.EmployeePendingApproval, outcome.Status);
        Assert.True(EmployeeApprovalRequestHelper.TryParse(capturedNotes, out _, out _, out string? payloadJson));
        ClientApprovalPayload? payload = EmployeeApprovalRequestHelper.DeserializePayload<ClientApprovalPayload>(payloadJson);
        Assert.NotNull(payload);
        Assert.Equal("u5", payload!.UserName);
        Assert.Null(payload.Password);
        Assert.Equal("اسم شخصي", payload.Name);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UpdateClientAsync_EmployeeFlagCannotForceMikroTikPush()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Clients.Add(MinimalClient(5, "u5", 2, 1));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        Mock<IEmployeeServiceApprovalRequestService> approvals = new(MockBehavior.Strict);
        approvals
            .Setup(a => a.CreatePendingAsync(2, "emp-1", FeatureKeys.Clients, It.IsAny<string>(), 0m, It.IsAny<CancellationToken>()))
            .ReturnsAsync(42);

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object, approvals.Object);
        ClientEditOutcome outcome = await sut.UpdateClientAsync(new ClientEditRequest
        {
            ClientId = 5,
            SubmittedClient = new Client { Id = 5, Name = "New Name", UserName = "u5-new", ProfileId = 1 },
            NetworkId = 2,
            ActorUserId = "emp-1",
            IsEmployee = true,
            ApplyMikroTikChanges = true
        });

        Assert.Equal(ClientEditStatus.EmployeePendingApproval, outcome.Status);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CreateClientAsync_Employee_CreatesPendingRequestWithoutMikroTik()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Profiles.Add(new Profile
        {
            Id = 1,
            Name = "10M",
            NetworkId = 2,
            MikroTikServerId = 9,
            IsActive = true,
            Type = ProfileType.Internet,
            BillingCycle = BillingCycle.Monthly,
            Price = 0,
            DownloadSpeed = 10
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        Mock<IEmployeeServiceApprovalRequestService> approvals = new(MockBehavior.Strict);
        string? capturedNotes = null;
        approvals
            .Setup(a => a.CreatePendingAsync(2, "emp-1", FeatureKeys.Clients, It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .Callback<int, string, string, string, decimal, CancellationToken>((_, _, _, notes, _, _) => capturedNotes = notes)
            .ReturnsAsync(42);

        ClientProvisioningService sut = CreateSut(db, mikroTik.Object, approvals.Object);
        ClientCreateOutcome outcome = await sut.CreateClientAsync(new ClientCreateRequest
        {
            Client = new Client
            {
                Name = "مشترك موظف",
                SID = "1234567890",
                UserName = "emp-create",
                Password = "secret12",
                ProfileId = 1,
                PhoneNumber = "0999999999",
                MikroTikServerId = 9
            },
            NetworkId = 2,
            ActorUserId = "emp-1",
            IsEmployee = true
        });

        Assert.Equal(ClientCreateStatus.EmployeePendingApproval, outcome.Status);
        Client saved = await db.Clients.SingleAsync(c => c.UserName == "emp-create");
        Assert.False(saved.IsActive);
        Assert.Equal(EmployeeApprovalStates.PendingClientConnectionStatus, saved.ConnectionStatus);
        Assert.True(EmployeeApprovalRequestHelper.TryParse(capturedNotes, out EmployeeApprovalRequestKind kind, out int entityId, out string? payloadJson));
        Assert.Equal(EmployeeApprovalRequestKind.ClientCreate, kind);
        Assert.Equal(saved.Id, entityId);
        Assert.True(string.IsNullOrWhiteSpace(payloadJson));
        mikroTik.VerifyNoOtherCalls();
        approvals.VerifyAll();
    }

    [Fact]
    public async Task ValidateForCreate_MissingRequiredFields_ReturnsErrors()
    {
        await using ApplicationDbContext db = CreateDb();
        ClientProvisioningService sut = CreateSut(db, Mock.Of<IMikroTikPppoeUserService>());
        ClientValidationResult result = sut.ValidateForCreate(new Client());
        Assert.False(result.IsValid);
        Assert.True(result.Errors.ContainsKey("Name"));
        Assert.True(result.Errors.ContainsKey("UserName"));
    }

    [Fact]
    public async Task DeleteClientAsync_RemovesLinkedPortalUserSoUsernameCanBeReused()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(MinimalClient(41, "reuse-me", 2, 9));
        db.Users.Add(new ApplicationUser
        {
            Id = "portal-41",
            UserName = "reuse-me",
            NormalizedUserName = "REUSE-ME",
            Email = "reuse-me@radatik.local",
            ClientId = 41,
            NetworkId = 2,
            FullName = "reuse-me"
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.DeletePPPoEUser("reuse-me", 9)).ReturnsAsync(true);

        Mock<UserManager<ApplicationUser>> userManager = BuildUserManagerMock();
        userManager.Setup(m => m.GetRolesAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(new List<string> { RoleNames.Client });
        userManager.Setup(m => m.DeleteAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(IdentityResult.Success)
            .Callback<ApplicationUser>(user =>
            {
                ApplicationUser? tracked = db.Users.FirstOrDefault(u => u.Id == user.Id);
                if (tracked != null)
                {
                    db.Users.Remove(tracked);
                    db.SaveChanges();
                }
            });

        ClientProvisioningService sut = new(
            db,
            mikroTik.Object,
            userManager.Object,
            Mock.Of<IUsageBasedSubscriptionChargeService>(),
            Mock.Of<IEmployeeServiceApprovalRequestService>(),
            new ErpCustomerLinkService(db),
            Mock.Of<ICompanyPriceOfferService>(),
            Mock.Of<IClientPhoneDuplicateService>(),
            BuildSmartPaySettingsNone(),
            Mock.Of<ILogger<ClientProvisioningService>>());

        ClientOperationOutcome outcome = await sut.DeleteClientAsync(41, 2);

        Assert.True(outcome.IsSuccess);
        Assert.Empty(await db.Clients.ToListAsync());
        Assert.Empty(await db.Users.ToListAsync());
        userManager.Verify(m => m.DeleteAsync(It.Is<ApplicationUser>(u => u.UserName == "reuse-me")), Times.Once);
    }

    [Fact]
    public async Task CreateClientAsync_Admin_ReclaimsOrphanPortalUserWithSameUserName()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.Profiles.Add(new Profile
        {
            Id = 1,
            Name = "10M",
            NetworkId = 2,
            MikroTikServerId = 9,
            IsActive = true,
            Type = ProfileType.Internet,
            BillingCycle = BillingCycle.Monthly,
            Price = 0,
            DownloadSpeed = 10
        });
        db.Users.Add(new ApplicationUser
        {
            Id = "orphan-portal",
            UserName = "come-back",
            NormalizedUserName = "COME-BACK",
            Email = "come-back@radatik.local",
            ClientId = 999,
            NetworkId = 2,
            FullName = "come-back"
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.AddPPPoEUser(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        Mock<UserManager<ApplicationUser>> userManager = BuildUserManagerMock();
        userManager.Setup(m => m.FindByNameAsync(It.IsAny<string>()))
            .Returns((string name) => Task.FromResult(db.Users.FirstOrDefault(u => u.UserName == name)));
        userManager.Setup(m => m.GetRolesAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(new List<string> { RoleNames.Client });
        userManager.Setup(m => m.DeleteAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(IdentityResult.Success)
            .Callback<ApplicationUser>(user =>
            {
                ApplicationUser? tracked = db.Users.FirstOrDefault(u => u.Id == user.Id);
                if (tracked != null)
                {
                    db.Users.Remove(tracked);
                    db.SaveChanges();
                }
            });
        userManager.Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .ReturnsAsync(IdentityResult.Success)
            .Callback<ApplicationUser, string>((user, _) =>
            {
                if (string.IsNullOrWhiteSpace(user.Id))
                {
                    user.Id = Guid.NewGuid().ToString("N");
                }

                db.Users.Add(user);
                db.SaveChanges();
            });
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), "Client"))
            .ReturnsAsync(IdentityResult.Success);

        Mock<IUsageBasedSubscriptionChargeService> usage = new(MockBehavior.Strict);
        usage.Setup(u => u.EstimateImportChargeAsync(2, PricingChargeUnit.PerSubscriber, 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UsageImportChargeEstimate
            {
                RequiredAmountSyp = 0m,
                WalletBalance = 1000m
            });
        usage.Setup(u => u.ChargeUsageIncreaseAsync(2, "admin-1", PricingChargeUnit.PerSubscriber, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        Mock<ICompanyPriceOfferService> priceOffers = new();
        priceOffers
            .Setup(p => p.TryApplyActiveNewSubscriberOfferAsync(
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(PriceOfferOperationResult.Fail("لا يوجد عرض"));

        ClientProvisioningService sut = new(
            db,
            mikroTik.Object,
            userManager.Object,
            usage.Object,
            Mock.Of<IEmployeeServiceApprovalRequestService>(),
            new ErpCustomerLinkService(db),
            priceOffers.Object,
            BuildPhoneDupNone(),
            BuildSmartPaySettingsNone(),
            Mock.Of<ILogger<ClientProvisioningService>>());

        ClientCreateOutcome outcome = await sut.CreateClientAsync(new ClientCreateRequest
        {
            Client = new Client
            {
                Name = "عاد",
                SID = "1234567890",
                UserName = "come-back",
                Password = "secret12",
                ProfileId = 1,
                PhoneNumber = "0999999999",
                MikroTikServerId = 9
            },
            NetworkId = 2,
            ActorUserId = "admin-1",
            IsEmployee = false
        });

        Assert.Equal(ClientCreateStatus.Success, outcome.Status);
        Assert.NotNull(await db.Clients.SingleOrDefaultAsync(c => c.UserName == "come-back"));
        userManager.Verify(m => m.DeleteAsync(It.Is<ApplicationUser>(u => u.Id == "orphan-portal")), Times.Once);
        userManager.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>(), "secret12"), Times.Once);
    }

    private static ClientProvisioningService CreateSut(
        ApplicationDbContext db,
        IMikroTikPppoeUserService mikroTik,
        IEmployeeServiceApprovalRequestService? approvals = null)
    {
        Mock<UserManager<ApplicationUser>> userManager = BuildUserManagerMock();
        userManager.Setup(m => m.GetRolesAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(new List<string> { RoleNames.Client });
        userManager.Setup(m => m.FindByNameAsync(It.IsAny<string>()))
            .ReturnsAsync((ApplicationUser?)null);
        userManager.Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.DeleteAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(IdentityResult.Success)
            .Callback<ApplicationUser>(user =>
            {
                ApplicationUser? tracked = db.Users.Local.FirstOrDefault(u => u.Id == user.Id)
                    ?? db.Users.FirstOrDefault(u => u.Id == user.Id);
                if (tracked != null)
                {
                    db.Users.Remove(tracked);
                }
            });
        userManager.Setup(m => m.UpdateAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(IdentityResult.Success);

        Mock<ICompanyPriceOfferService> priceOffers = new();
        priceOffers
            .Setup(p => p.TryApplyActiveNewSubscriberOfferAsync(
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(PriceOfferOperationResult.Fail("لا يوجد عرض"));

        Mock<IClientPhoneDuplicateService> phoneDup = new();
        phoneDup.Setup(p => p.CheckAsync(
                It.IsAny<string?>(),
                It.IsAny<int>(),
                It.IsAny<int?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(ClientPhoneDuplicateResult.None());
        phoneDup.Setup(p => p.CheckSidAsync(
                It.IsAny<string?>(),
                It.IsAny<int>(),
                It.IsAny<int?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(ClientPhoneDuplicateResult.None());

        return new(
            db,
            mikroTik,
            userManager.Object,
            Mock.Of<IUsageBasedSubscriptionChargeService>(),
            approvals ?? Mock.Of<IEmployeeServiceApprovalRequestService>(),
            new ErpCustomerLinkService(db),
            priceOffers.Object,
            phoneDup.Object,
            BuildSmartPaySettingsNone(),
            Mock.Of<ILogger<ClientProvisioningService>>());
    }

    private static ISmartPaySettingsService BuildSmartPaySettingsNone()
    {
        Mock<ISmartPaySettingsService> smartPay = new();
        smartPay
            .Setup(s => s.GetOptionsForNetworkAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SmartPayCompanyOptions());
        return smartPay.Object;
    }

    private static IClientPhoneDuplicateService BuildPhoneDupNone()
    {
        Mock<IClientPhoneDuplicateService> phoneDup = new();
        phoneDup.Setup(p => p.CheckAsync(
                It.IsAny<string?>(),
                It.IsAny<int>(),
                It.IsAny<int?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(ClientPhoneDuplicateResult.None());
        phoneDup.Setup(p => p.CheckSidAsync(
                It.IsAny<string?>(),
                It.IsAny<int>(),
                It.IsAny<int?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(ClientPhoneDuplicateResult.None());
        return phoneDup.Object;
    }

    private static Client MinimalClient(
        int id,
        string userName,
        int networkId,
        int? serverId = null,
        bool isCrossServerDuplicate = false) =>
        new()
        {
            Id = id,
            Name = userName,
            UserName = userName,
            Password = "pass",
            SID = "1234567890",
            PhoneNumber = "0999999999",
            NetworkId = networkId,
            ProfileId = 1,
            MikroTikServerId = serverId,
            IsCrossServerDuplicate = isCrossServerDuplicate
        };

    private static Mock<UserManager<ApplicationUser>> BuildUserManagerMock()
    {
        Mock<IUserStore<ApplicationUser>> store = new();
        return new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new ApplicationDbContext(options);
    }
}
