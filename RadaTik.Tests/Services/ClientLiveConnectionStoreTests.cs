using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientLiveConnectionStoreTests
{
    [Fact]
    public void SetServerResult_KeepsNamesOnTransientFailuresUntilCircuitOpens()
    {
        ClientLiveConnectionStore store = new();
        store.SetServerResult(4, ["user-a", "user-b"], succeeded: true);

        store.SetServerResult(4, [], succeeded: false);
        Assert.True(store.TryGetServerSnapshot(4, out ServerPppSessionsSnapshot? soft));
        Assert.True(soft!.Succeeded);
        Assert.Equal(2, soft.Names.Count);
        Assert.NotNull(soft.LastFailureAt);
        Assert.True(store.GetUsableSessionNames([4]).ContainsKey(4));

        store.SetServerResult(4, [], succeeded: false);
        Assert.False(store.IsCircuitOpen(4));

        store.SetServerResult(4, [], succeeded: false);
        Assert.True(store.IsCircuitOpen(4));
        Assert.True(store.TryGetServerSnapshot(4, out ServerPppSessionsSnapshot? hard));
        Assert.False(hard!.Succeeded);
        Assert.Empty(hard.Names);
        Assert.False(store.GetUsableSessionNames([4]).ContainsKey(4));
    }

    [Fact]
    public void GetUsableSessionNames_IgnoresFailedServerSnapshots()
    {
        ClientLiveConnectionStore store = new();
        store.SetServerResult(1, ["online-a"], succeeded: true);
        store.SetServerResult(2, ["stale-b"], succeeded: true);
        store.SetServerResult(2, [], succeeded: false);
        store.SetServerResult(2, [], succeeded: false);
        store.SetServerResult(2, [], succeeded: false);

        IReadOnlyDictionary<int, IReadOnlyCollection<string>> usable = store.GetUsableSessionNames([1, 2]);
        Assert.True(usable.ContainsKey(1));
        Assert.Contains("online-a", usable[1]);
        Assert.False(usable.ContainsKey(2));
    }

    [Fact]
    public void SetServerResult_KeepsNamesOnSuspiciousEmptySuccess()
    {
        ClientLiveConnectionStore store = new();
        store.SetServerResult(1, ["online-a"], succeeded: true);
        store.SetServerResult(1, [], succeeded: true);

        Assert.True(store.TryGetServerSnapshot(1, out ServerPppSessionsSnapshot? snapshot));
        Assert.True(snapshot!.Succeeded);
        Assert.Equal(new[] { "online-a" }, snapshot.Names);
    }

    [Fact]
    public void CircuitOpensAfterConsecutiveFailures()
    {
        ClientLiveConnectionStore store = new();
        store.SetServerResult(3, [], succeeded: false);
        store.SetServerResult(3, [], succeeded: false);
        Assert.False(store.IsCircuitOpen(3));
        store.SetServerResult(3, [], succeeded: false);
        Assert.True(store.IsCircuitOpen(3));

        store.SetServerResult(3, ["x"], succeeded: true);
        Assert.False(store.IsCircuitOpen(3));
    }

    [Fact]
    public void CircuitExpiry_ResetsFailuresAndClearsFailedSnapshot()
    {
        ClientLiveConnectionStore store = new();
        store.SetServerResult(5, ["user-a"], succeeded: true);
        store.SetServerResult(5, [], succeeded: false);
        store.SetServerResult(5, [], succeeded: false);
        store.SetServerResult(5, [], succeeded: false);
        Assert.True(store.IsCircuitOpen(5));

        DateTimeOffset afterCoolDown =
            DateTimeOffset.UtcNow.Add(ClientLiveConnectionStore.CircuitOpenDuration).AddSeconds(1);
        Assert.False(store.IsCircuitOpen(5, afterCoolDown));
        Assert.False(store.TryGetServerSnapshot(5, out _));

        // فشل واحد بعد التهدئة لا يعيد فتح القاطع فوراً (العداد صُفّر).
        store.SetServerResult(5, [], succeeded: false);
        Assert.False(store.IsCircuitOpen(5));
    }

    [Fact]
    public void CompanySnapshot_IsCopiedOnRead()
    {
        ClientLiveConnectionStore store = new();
        store.SetCompanySnapshot(new CompanyLiveConnectionSnapshot(
            10,
            [1, 2],
            DateTimeOffset.UtcNow,
            Ready: true));

        Assert.True(store.TryGetCompanySnapshot(10, out CompanyLiveConnectionSnapshot? first));
        first!.ConnectedClientIds.Add(99);

        Assert.True(store.TryGetCompanySnapshot(10, out CompanyLiveConnectionSnapshot? second));
        Assert.DoesNotContain(99, second!.ConnectedClientIds);
        Assert.True(second.Ready);
    }
}
