using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientRowSnapshotServiceTests
{
    [Fact]
    public async Task GetRowsAsync_EmptyIds_ReturnsEmpty()
    {
        await using ApplicationDbContext db = CreateDb();
        ClientRowSnapshotService sut = new(db);

        IReadOnlyList<ClientRowSnapshotItem> rows = await sut.GetRowsAsync(5, Array.Empty<int>());

        Assert.Empty(rows);
    }

    [Fact]
    public async Task GetRowsAsync_ReturnsScopedClientsWithPendingFlag()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 5, Name = "N", Balance = 0 });
        db.Profiles.Add(new Profile { Id = 1, Name = "P", NetworkId = 5 });
        db.Clients.AddRange(
            new Client
            {
                Id = 1,
                Name = "c1",
                UserName = "u1",
                Password = "p",
                SID = "1",
                PhoneNumber = "0",
                ProfileId = 1,
                NetworkId = 5,
                IsActive = true,
                ConnectionStatus = EmployeeApprovalStates.PendingClientConnectionStatus,
                AccountExpirationDate = DateTime.Now.AddDays(3)
            },
            new Client
            {
                Id = 2,
                Name = "c2",
                UserName = "u2",
                Password = "p",
                SID = "2",
                PhoneNumber = "0",
                ProfileId = 1,
                NetworkId = 9,
                IsActive = true
            });
        await db.SaveChangesAsync();

        ClientRowSnapshotService sut = new(db);
        IReadOnlyList<ClientRowSnapshotItem> rows = await sut.GetRowsAsync(5, [1, 2]);

        Assert.Single(rows);
        Assert.Equal(1, rows[0].Id);
        Assert.True(rows[0].IsPending);
        Assert.Equal("P", rows[0].ProfileName);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
