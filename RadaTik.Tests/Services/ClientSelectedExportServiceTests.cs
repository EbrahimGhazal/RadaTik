using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientSelectedExportServiceTests
{
    [Fact]
    public async Task BuildSelectedExportAsync_EmptyIds_ReturnsError()
    {
        await using ApplicationDbContext db = CreateDb();
        ClientSelectedExportService sut = new(db);

        (string? error, SelectedClientsExportViewModel? model) =
            await sut.BuildSelectedExportAsync(10, Array.Empty<int>());

        Assert.NotNull(error);
        Assert.Null(model);
    }

    [Fact]
    public async Task BuildSelectedExportAsync_ReturnsOrderedRowsForScope()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 10, Name = "شركة الاختبار", Balance = 0 });
        db.Profiles.Add(new Profile { Id = 1, Name = "باقة", NetworkId = 10 });
        db.Clients.AddRange(
            MakeClient(2, "B", 10),
            MakeClient(1, "A", 10),
            MakeClient(3, "Out", 99));
        await db.SaveChangesAsync();

        ClientSelectedExportService sut = new(db);
        (string? error, SelectedClientsExportViewModel? model) =
            await sut.BuildSelectedExportAsync(10, [2, 1]);

        Assert.Null(error);
        Assert.NotNull(model);
        Assert.Equal(2, model!.Count);
        Assert.Equal("شركة الاختبار", model.CompanyName);
        // ترتيب التحديد: 2 ثم 1
        Assert.Contains("B", model.Rows[0]);
        Assert.Contains("A", model.Rows[1]);
        Assert.DoesNotContain(model.Rows, row => row.Contains("Out"));
    }

    private static Client MakeClient(int id, string name, int networkId) => new()
    {
        Id = id,
        Name = name,
        UserName = $"u{id}",
        Password = "p",
        SID = $"{id}",
        PhoneNumber = "0",
        ProfileId = 1,
        NetworkId = networkId,
        IsActive = true,
        Balance = 100
    };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
