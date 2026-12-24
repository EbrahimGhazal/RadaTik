using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.MikroTikSync;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class MikroTikSyncQueueTests
{
    [Fact]
    public async Task Enqueue_SurvivesNewQueueInstance_AndCanBeClaimed()
    {
        string dbName = $"mikrotik-outbox-{Guid.NewGuid():N}";
        await using ServiceProvider provider = BuildProvider(dbName);
        MikroTikSyncQueue first = CreateQueue(provider);

        await first.EnqueueAsync(new MikroTikSyncJob
        {
            EntityType = nameof(Client),
            EntityId = 42,
            Action = MikroTikSyncAction.Update,
            ServerId = 7,
            UserName = "pppoe-user"
        });

        MikroTikSyncQueue restarted = CreateQueue(provider);
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(5));
        MikroTikSyncJob claimed = await restarted.DequeueAsync(cts.Token);

        Assert.True(claimed.OutboxId > 0);
        Assert.Equal(42, claimed.EntityId);
        Assert.Equal(MikroTikSyncAction.Update, claimed.Action);
        Assert.Equal("pppoe-user", claimed.UserName);

        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        MikroTikSyncOutboxItem row = Assert.Single(db.MikroTikSyncOutboxItems);
        Assert.Equal(MikroTikSyncOutboxStatus.Processing, row.Status);
        Assert.Equal(1, row.AttemptCount);
    }

    [Fact]
    public async Task Complete_RemovesDurableJob()
    {
        string dbName = $"mikrotik-outbox-{Guid.NewGuid():N}";
        await using ServiceProvider provider = BuildProvider(dbName);
        MikroTikSyncQueue queue = CreateQueue(provider);

        await queue.EnqueueAsync(new MikroTikSyncJob
        {
            EntityType = nameof(Profile),
            EntityId = 9,
            Action = MikroTikSyncAction.Add,
            ServerId = 3,
            ProfileName = "10M"
        });

        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(5));
        MikroTikSyncJob claimed = await queue.DequeueAsync(cts.Token);
        await queue.CompleteAsync(claimed);

        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Empty(db.MikroTikSyncOutboxItems);
    }

    [Fact]
    public async Task Fail_RequeuesUntilMaxAttempts_ThenMarksFailed()
    {
        string dbName = $"mikrotik-outbox-{Guid.NewGuid():N}";
        await using ServiceProvider provider = BuildProvider(dbName);
        MikroTikSyncQueue queue = CreateQueue(provider);

        await queue.EnqueueAsync(new MikroTikSyncJob
        {
            EntityType = nameof(Client),
            EntityId = 5,
            Action = MikroTikSyncAction.SetActiveStatus,
            ServerId = 1,
            UserName = "retry-user"
        });

        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(8));
        for (int attempt = 1; attempt <= MikroTikSyncQueue.MaxAttempts; attempt++)
        {
            await ForceAvailableAsync(provider);
            MikroTikSyncJob claimed = await queue.DequeueAsync(cts.Token);
            await queue.FailAsync(claimed, $"fail-{attempt}");
        }

        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        MikroTikSyncOutboxItem row = Assert.Single(db.MikroTikSyncOutboxItems);
        Assert.Equal(MikroTikSyncOutboxStatus.Failed, row.Status);
        Assert.Equal(MikroTikSyncQueue.MaxAttempts, row.AttemptCount);
        Assert.Equal("fail-8", row.LastError);
    }

    [Fact]
    public async Task Restart_RestoresProcessingJobToPending()
    {
        string dbName = $"mikrotik-outbox-{Guid.NewGuid():N}";
        await using ServiceProvider provider = BuildProvider(dbName);
        MikroTikSyncQueue first = CreateQueue(provider);

        await first.EnqueueAsync(new MikroTikSyncJob
        {
            EntityType = nameof(Client),
            EntityId = 11,
            Action = MikroTikSyncAction.Delete,
            ServerId = 2,
            UserName = "gone-user"
        });

        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(5));
        MikroTikSyncJob claimed = await first.DequeueAsync(cts.Token);
        Assert.True(claimed.OutboxId > 0);

        MikroTikSyncQueue restarted = CreateQueue(provider);
        MikroTikSyncJob restored = await restarted.DequeueAsync(cts.Token);
        Assert.Equal(claimed.OutboxId, restored.OutboxId);
        Assert.Equal("gone-user", restored.UserName);
    }

    private static ServiceProvider BuildProvider(string dbName)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(options => options.UseInMemoryDatabase(dbName));
        return services.BuildServiceProvider();
    }

    private static MikroTikSyncQueue CreateQueue(ServiceProvider provider) =>
        new(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<MikroTikSyncQueue>.Instance);

    private static async Task ForceAvailableAsync(ServiceProvider provider)
    {
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        foreach (MikroTikSyncOutboxItem item in db.MikroTikSyncOutboxItems)
        {
            if (item.Status == MikroTikSyncOutboxStatus.Pending)
            {
                item.AvailableAtUtc = DateTime.UtcNow.AddSeconds(-1);
            }
        }

        await db.SaveChangesAsync();
    }
}
