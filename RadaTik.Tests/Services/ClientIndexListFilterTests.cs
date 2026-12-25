using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientIndexListFilterTests
{
    [Fact]
    public void Search_FindsClientOutsideFirstPage()
    {
        List<ClientIndexLightRow> rows = [];
        for (int i = 1; i <= 50; i++)
        {
            rows.Add(new ClientIndexLightRow
            {
                Id = i,
                Name = i == 47 ? "مشترك نادر" : ("عميل " + i),
                UserName = "user" + i,
                IsActive = true,
                CreatedDate = new DateTime(2026, 1, 1).AddDays(i)
            });
        }

        var query = new ClientIndexListQuery { Search = "نادر", Status = "all", Sort = "createdDate", Dir = "desc" };
        List<ClientIndexLightRow> matched = ClientIndexListFilter.Apply(
            rows, query, [], [], new DateTime(2026, 1, 1), DateTime.UtcNow);

        Assert.Single(matched);
        Assert.Equal(47, matched[0].Id);
    }

    [Fact]
    public void StatusVip_AndPagingWindow()
    {
        List<ClientIndexLightRow> rows =
        [
            new() { Id = 1, Name = "A", IsVip = true, IsActive = true, CreatedDate = DateTime.UtcNow },
            new() { Id = 2, Name = "B", IsVip = false, IsActive = true, CreatedDate = DateTime.UtcNow },
            new() { Id = 3, Name = "C", IsVip = true, IsActive = true, CreatedDate = DateTime.UtcNow }
        ];

        var query = new ClientIndexListQuery { Status = "vip", Sort = "fullName", Dir = "asc" };
        List<ClientIndexLightRow> matched = ClientIndexListFilter.Apply(
            rows, query, [], [], DateTime.UtcNow.AddMonths(-1), DateTime.UtcNow);

        Assert.Equal(2, matched.Count);
        Assert.Equal(new[] { 1, 3 }, matched.Select(r => r.Id).ToArray());
        Assert.Equal(40, ClientIndexListFilter.DefaultPageSize);
        Assert.Equal(0, ClientIndexListFilter.NormalizePageSize(0));
        Assert.Equal(100, ClientIndexListFilter.ResolveTake(100));
        Assert.Equal(5000, ClientIndexListFilter.ResolveTake(0));
    }

    [Fact]
    public void StatusOverdueInstallation_KeepsOnlyOverdueRows()
    {
        List<ClientIndexLightRow> rows =
        [
            new() { Id = 1, Name = "متأخر", IsActive = true, CreatedDate = DateTime.UtcNow, IsOverdueInstallation = true },
            new() { Id = 2, Name = "عادي", IsActive = true, CreatedDate = DateTime.UtcNow, IsOverdueInstallation = false }
        ];

        var query = new ClientIndexListQuery { Status = "overdueInstallation", Sort = "fullName", Dir = "asc" };
        List<ClientIndexLightRow> matched = ClientIndexListFilter.Apply(
            rows, query, [], [], DateTime.UtcNow.AddMonths(-1), DateTime.UtcNow);

        Assert.Single(matched);
        Assert.Equal(1, matched[0].Id);
    }
}
