using RadaTik.Models;
using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientLiveConnectionMatcherTests
{
    [Fact]
    public void Match_IncludesDisabledClientOnSameServer()
    {
        List<Client> clients =
        [
            new() { Id = 1, UserName = "user-a", MikroTikServerId = 10, IsActive = false },
            new() { Id = 2, UserName = "user-b", MikroTikServerId = 10, IsActive = true }
        ];
        Dictionary<int, IReadOnlyCollection<string>> sessions = new()
        {
            [10] = ["user-a", "user-b"]
        };

        HashSet<int> ids = ClientLiveConnectionMatcher.Match(clients, sessions);

        Assert.Equal(new[] { 1, 2 }, ids.OrderBy(id => id).ToArray());
    }

    [Fact]
    public void Match_PrefersSameServerWhenUsernameExistsOnMultipleTowers()
    {
        List<Client> clients =
        [
            new() { Id = 1, UserName = "same-user", MikroTikServerId = 10, IsActive = true },
            new() { Id = 2, UserName = "same-user", MikroTikServerId = 20, IsActive = true }
        ];
        Dictionary<int, IReadOnlyCollection<string>> sessions = new()
        {
            [20] = ["same-user"]
        };

        HashSet<int> ids = ClientLiveConnectionMatcher.Match(clients, sessions);

        Assert.Single(ids);
        Assert.Contains(2, ids);
    }

    [Fact]
    public void Match_FallsBackToUsernameWhenSessionServerHasNoLocalClient()
    {
        List<Client> clients =
        [
            new() { Id = 7, UserName = "copied-user", MikroTikServerId = 10, IsActive = true }
        ];
        Dictionary<int, IReadOnlyCollection<string>> sessions = new()
        {
            [20] = ["copied-user"]
        };

        HashSet<int> ids = ClientLiveConnectionMatcher.Match(clients, sessions);

        Assert.Single(ids);
        Assert.Contains(7, ids);
    }

    [Fact]
    public void Match_IncludesClientOnActiveServingServer()
    {
        List<Client> clients =
        [
            new()
            {
                Id = 9,
                UserName = "failover-user",
                MikroTikServerId = 10,
                ActiveServingServerId = 20,
                IsActive = true
            }
        ];
        Dictionary<int, IReadOnlyCollection<string>> sessions = new()
        {
            [20] = ["failover-user"]
        };

        HashSet<int> ids = ClientLiveConnectionMatcher.Match(clients, sessions);

        Assert.Single(ids);
        Assert.Contains(9, ids);
    }

    [Fact]
    public void Match_UsesCompactNameEquality()
    {
        List<Client> clients =
        [
            new() { Id = 4, UserName = "user one", MikroTikServerId = 5, IsActive = true }
        ];
        Dictionary<int, IReadOnlyCollection<string>> sessions = new()
        {
            [5] = ["userone"]
        };

        HashSet<int> ids = ClientLiveConnectionMatcher.Match(clients, sessions);

        Assert.Single(ids);
        Assert.Contains(4, ids);
    }

    [Fact]
    public void MatchClientServers_UsesPresenceWhenHomeServerDiffers()
    {
        List<Client> clients =
        [
            new()
            {
                Id = 7,
                UserName = "mall-user",
                MikroTikServerId = 7,
                ActiveServingServerId = 7,
                IsActive = true,
                ServerPresences =
                [
                    new ClientServerPresence { ClientId = 7, MikroTikServerId = 7 },
                    new ClientServerPresence { ClientId = 7, MikroTikServerId = 10 }
                ]
            }
        ];
        Dictionary<int, IReadOnlyCollection<string>> sessions = new()
        {
            [10] = ["mall-user"]
        };

        Dictionary<int, HashSet<int>> map = ClientLiveConnectionMatcher.MatchClientServers(clients, sessions);

        Assert.True(map.TryGetValue(7, out HashSet<int>? servers));
        Assert.Equal(new[] { 10 }, servers!.OrderBy(id => id).ToArray());
    }

    [Fact]
    public void MatchClientServers_ReturnsServerWhereSessionIsActive()
    {
        List<Client> clients =
        [
            new() { Id = 7, UserName = "copied-user", MikroTikServerId = 10, IsActive = true }
        ];
        Dictionary<int, IReadOnlyCollection<string>> sessions = new()
        {
            [20] = ["copied-user"]
        };

        Dictionary<int, HashSet<int>> map = ClientLiveConnectionMatcher.MatchClientServers(clients, sessions);

        Assert.True(map.TryGetValue(7, out HashSet<int>? servers));
        Assert.Equal(new[] { 20 }, servers!.OrderBy(id => id).ToArray());
    }
}
