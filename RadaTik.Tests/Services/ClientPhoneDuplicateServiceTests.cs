using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientPhoneDuplicateServiceTests
{
    [Fact]
    public async Task CheckAsync_SameCompany_Blocks()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Company" });
        db.Networks.Add(new Network { Id = 2, Name = "Branch", ParentNetworkId = 1 });
        db.Clients.Add(new Client
        {
            Id = 10,
            Name = "Existing",
            UserName = "exist1",
            Password = "p",
            SID = "1111111111",
            PhoneNumber = "0999111222",
            NetworkId = 2
        });
        await db.SaveChangesAsync();

        ClientPhoneDuplicateService sut = new(db);
        ClientPhoneDuplicateResult result = await sut.CheckAsync("0999-111-222", networkId: 1);

        Assert.Equal(ClientPhoneDuplicateKind.SameCompany, result.Kind);
        Assert.True(result.BlocksSave);
        Assert.Contains("نفس الشركة", result.Message);
    }

    [Fact]
    public async Task CheckAsync_OtherCompany_RequiresAck()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "CompanyA" });
        db.Networks.Add(new Network { Id = 3, Name = "CompanyB" });
        db.Clients.Add(new Client
        {
            Id = 10,
            Name = "Other",
            UserName = "other1",
            Password = "p",
            SID = "1111111111",
            PhoneNumber = "0999111222",
            NetworkId = 3
        });
        await db.SaveChangesAsync();

        ClientPhoneDuplicateService sut = new(db);
        ClientPhoneDuplicateResult result = await sut.CheckAsync("0999111222", networkId: 1);

        Assert.Equal(ClientPhoneDuplicateKind.OtherCompany, result.Kind);
        Assert.True(result.RequiresOtherCompanyAcknowledgement);
        Assert.False(result.BlocksSave);
        Assert.Contains("شركة أخرى", result.Message);
    }

    [Fact]
    public async Task CheckAsync_ExcludeSelf_OnEdit()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Company" });
        db.Clients.Add(new Client
        {
            Id = 10,
            Name = "Self",
            UserName = "self1",
            Password = "p",
            SID = "1111111111",
            PhoneNumber = "0999111222",
            NetworkId = 1
        });
        await db.SaveChangesAsync();

        ClientPhoneDuplicateService sut = new(db);
        ClientPhoneDuplicateResult result = await sut.CheckAsync(
            "0999111222",
            networkId: 1,
            excludeClientId: 10);

        Assert.Equal(ClientPhoneDuplicateKind.None, result.Kind);
    }

    [Fact]
    public async Task CheckSidAsync_SameCompany_Blocks()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Company" });
        db.Networks.Add(new Network { Id = 2, Name = "Branch", ParentNetworkId = 1 });
        db.Clients.Add(new Client
        {
            Id = 10,
            Name = "Existing",
            UserName = "exist1",
            Password = "p",
            SID = "1234567890",
            PhoneNumber = "0999000001",
            NetworkId = 2
        });
        await db.SaveChangesAsync();

        ClientPhoneDuplicateService sut = new(db);
        ClientPhoneDuplicateResult result = await sut.CheckSidAsync("1234567890", networkId: 1);

        Assert.Equal(ClientPhoneDuplicateKind.SameCompany, result.Kind);
        Assert.Equal(ClientIdentityDuplicateField.Sid, result.Field);
        Assert.True(result.BlocksSave);
    }

    [Fact]
    public async Task CheckSidAsync_OtherCompany_RequiresAck()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "CompanyA" });
        db.Networks.Add(new Network { Id = 3, Name = "CompanyB" });
        db.Clients.Add(new Client
        {
            Id = 10,
            Name = "Other",
            UserName = "other1",
            Password = "p",
            SID = "1234567890",
            PhoneNumber = "0999000002",
            NetworkId = 3
        });
        await db.SaveChangesAsync();

        ClientPhoneDuplicateService sut = new(db);
        ClientPhoneDuplicateResult result = await sut.CheckSidAsync("1234567890", networkId: 1);

        Assert.Equal(ClientPhoneDuplicateKind.OtherCompany, result.Kind);
        Assert.True(result.RequiresOtherCompanyAcknowledgement);
    }

    [Fact]
    public async Task ListCompanyDuplicatesAsync_GroupsPhoneAndSid()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Company" });
        db.Clients.AddRange(
            new Client
            {
                Id = 1,
                Name = "A",
                UserName = "a1",
                Password = "p",
                SID = "5555555555",
                PhoneNumber = "0999111000",
                NetworkId = 1
            },
            new Client
            {
                Id = 2,
                Name = "B",
                UserName = "b1",
                Password = "p",
                SID = "6666666666",
                PhoneNumber = "0999-111-000",
                NetworkId = 1
            },
            new Client
            {
                Id = 3,
                Name = "C",
                UserName = "c1",
                Password = "p",
                SID = "5555555555",
                PhoneNumber = "0988777666",
                NetworkId = 1
            });
        await db.SaveChangesAsync();

        ClientPhoneDuplicateService sut = new(db);
        IReadOnlyList<ClientIdentityDuplicateGroup> groups = await sut.ListCompanyDuplicatesAsync(1);

        Assert.Contains(groups, g => g.Field == ClientIdentityDuplicateField.Phone && g.Members.Count == 2);
        Assert.Contains(groups, g => g.Field == ClientIdentityDuplicateField.Sid && g.Members.Count == 2);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
