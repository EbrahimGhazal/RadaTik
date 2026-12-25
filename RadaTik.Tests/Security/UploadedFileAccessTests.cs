using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Security;

public sealed class UploadedFileAccessTests
{
    [Fact]
    public async Task NetworkAdmin_CanReadOwnClientId_AndNotOtherNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(CreateClient(11, 1));
        db.Clients.Add(CreateClient(22, 2));
        await db.SaveChangesAsync();

        UploadedFileAccess access = CreateAccess(db, [1]);
        ClaimsPrincipal admin = Principal("admin-1", RoleNames.NetworkAdministrator);

        Assert.True(await access.CanReadAsync("client-ids/11/id.jpg", admin));
        Assert.False(await access.CanReadAsync("client-ids/22/id.jpg", admin));
    }

    [Fact]
    public async Task Client_CanReadOnlyOwnIdentityImage()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(CreateClient(11, 1));
        db.Clients.Add(CreateClient(12, 1));
        db.Users.Add(new ApplicationUser { Id = "client-user", UserName = "subscriber", ClientId = 11, NetworkId = 1 });
        await db.SaveChangesAsync();

        UploadedFileAccess access = CreateAccess(db, [1]);
        ClaimsPrincipal client = Principal("client-user", RoleNames.Client);

        Assert.True(await access.CanReadAsync("client-ids/11/id.jpg", client));
        Assert.False(await access.CanReadAsync("client-ids/12/id.jpg", client));
    }

    [Fact]
    public async Task Receipt_IsBoundToOwningNetworkAndClient()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Users.Add(new ApplicationUser { Id = "client-user", UserName = "subscriber", ClientId = 11, NetworkId = 1 });
        db.ClientWalletTopUpRequests.Add(new ClientWalletTopUpRequest
        {
            ClientId = 11,
            NetworkId = 1,
            Amount = 10,
            PaymentMethodId = 1,
            RequestedByUserId = "client-user",
            ReceiptImagePath = "/uploads/receipts/own.jpg"
        });
        db.ClientWalletTopUpRequests.Add(new ClientWalletTopUpRequest
        {
            ClientId = 22,
            NetworkId = 2,
            Amount = 10,
            PaymentMethodId = 1,
            RequestedByUserId = "other",
            ReceiptImagePath = "/uploads/receipts/other.jpg"
        });
        await db.SaveChangesAsync();

        UploadedFileAccess managerAccess = CreateAccess(db, [1]);
        ClaimsPrincipal manager = Principal("admin-1", RoleNames.NetworkAdministrator);
        Assert.True(await managerAccess.CanReadAsync("receipts/own.jpg", manager));
        Assert.False(await managerAccess.CanReadAsync("receipts/other.jpg", manager));
        Assert.False(await managerAccess.CanReadAsync("receipts/missing.jpg", manager));

        UploadedFileAccess clientAccess = CreateAccess(db, [1]);
        ClaimsPrincipal client = Principal("client-user", RoleNames.Client);
        Assert.True(await clientAccess.CanReadAsync("receipts/own.jpg", client));
        Assert.False(await clientAccess.CanReadAsync("receipts/other.jpg", client));
    }

    [Fact]
    public async Task DocumentBrand_AndPathScopedFolders_FollowNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.CompanyDocumentAppearances.Add(new CompanyDocumentAppearance
        {
            CompanyNetworkId = 1,
            CustomLogoPath = "/uploads/document-brand/logo.png",
            StampImagePath = "/uploads/document-brand/stamp.png",
            SignatureImagePath = "/uploads/document-brand/sign.png"
        });
        await db.SaveChangesAsync();

        UploadedFileAccess access = CreateAccess(db, [1]);
        ClaimsPrincipal manager = Principal("admin-1", RoleNames.NetworkAdministrator);

        Assert.True(await access.CanReadAsync("document-brand/logo.png", manager));
        Assert.True(await access.CanReadAsync("document-brand/stamp.png", manager));
        Assert.True(await access.CanReadAsync("warehouse-items/1/9/item.jpg", manager));
        Assert.True(await access.CanReadAsync("price-offers/1/4/offer.jpg", manager));
        Assert.True(await access.CanReadAsync("social-posts/1/post.jpg", manager));
        Assert.False(await access.CanReadAsync("warehouse-items/2/9/item.jpg", manager));
        Assert.False(await access.CanReadAsync("unknown/secret.bin", manager));
    }

    [Fact]
    public async Task SystemEmployee_ReadsPrivateUploadsOnlyInsideCurrentNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(CreateClient(11, 1));
        db.Clients.Add(CreateClient(22, 2));
        await db.SaveChangesAsync();

        UploadedFileAccess access = CreateAccess(db, [1]);
        ClaimsPrincipal employee = Principal("noc-1", RoleNames.SystemEmployee);

        Assert.True(await access.CanReadAsync("client-ids/11/id.jpg", employee));
        Assert.False(await access.CanReadAsync("client-ids/22/id.jpg", employee));
    }

    [Fact]
    public async Task InactiveScope_DeniesPrivateUploads()
    {
        await using ApplicationDbContext db = CreateDb();
        var scope = new CurrentNetworkScope();
        var access = new UploadedFileAccess(db, scope);
        ClaimsPrincipal manager = Principal("admin-1", RoleNames.NetworkAdministrator);

        Assert.False(await access.CanReadAsync("client-ids/11/id.jpg", manager));
    }

    private static UploadedFileAccess CreateAccess(ApplicationDbContext db, int[] networkIds)
    {
        var scope = new CurrentNetworkScope();
        scope.SetScope(isFilterActive: true, bypassAllNetworks: false, networkIds);
        db.ApplyNetworkScope(scope);
        return new UploadedFileAccess(db, scope);
    }

    private static ClaimsPrincipal Principal(string userId, string role) =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Role, role)
        ], "test"));

    private static Client CreateClient(int id, int networkId) => new()
    {
        Id = id,
        Name = "Client " + id,
        UserName = "user" + id,
        Password = "pwd",
        SID = "1234567890",
        PhoneNumber = "0999999999",
        ProfileId = 1,
        NetworkId = networkId
    };

    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new ApplicationDbContext(options);
        db.Database.EnsureCreated();
        return db;
    }
}
