using System.Threading.Channels;

namespace RadaTik.Services.Notifications;

public interface INativePushQueue
{
    ValueTask EnqueueAsync(int notificationId, CancellationToken cancellationToken = default);
    ValueTask<int> DequeueAsync(CancellationToken cancellationToken = default);
}

public sealed class NativePushQueue : INativePushQueue
{
    private readonly Channel<int> _channel = Channel.CreateUnbounded<int>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false
    });

    public ValueTask EnqueueAsync(int notificationId, CancellationToken cancellationToken = default) =>
        _channel.Writer.WriteAsync(notificationId, cancellationToken);

    public ValueTask<int> DequeueAsync(CancellationToken cancellationToken = default) =>
        _channel.Reader.ReadAsync(cancellationToken);
}
