using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using Xunit;

namespace RadaTik.Tests.Services;

public class ErpCustomerLinkServiceTests
{
    [Fact]
    public async Task EnsureForClient_LinksTheCompanyOnce()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "الشركة" });
        db.Networks.Add(new Network { Id = 2, Name = "برج", ParentNetworkId = 1 });
        db.Clients.Add(new Client
        {
            Id = 15,
            Name = "أحمد محمد",
            UserName = "ahmad",
            Password = "secret",
            SID = "123",
            PhoneNumber = "0999000111",
            ResidenceAddress = "حي الوحدة",
            ProfileId = 1,
            NetworkId = 2
        });
        await db.SaveChangesAsync();

        ErpCustomerLinkService service = new(db);
        Client client = await db.Clients.SingleAsync();
        await service.EnsureForClientAsync(client, "admin-1");
        await service.EnsureForClientAsync(client, "admin-1");

        var customer = Assert.Single(db.ErpCustomers);
        Assert.Equal(1, customer.CompanyNetworkId);
        Assert.Equal(15, customer.ClientId);
        Assert.Equal("أحمد محمد", customer.Name);
        Assert.Equal("0999000111", customer.Phone);
        Assert.Equal("حي الوحدة", customer.Address);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
