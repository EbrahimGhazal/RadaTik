namespace RadaTik.Services.Notifications;

public sealed class NativePushBackgroundService : BackgroundService
{
    private readonly INativePushQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NativePushBackgroundService> _logger;

    public NativePushBackgroundService(
        INativePushQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<NativePushBackgroundService> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            int notificationId;
            try
            {
                notificationId = await _queue.DequeueAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                using IServiceScope scope = _scopeFactory.CreateScope();
                NativePushDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<NativePushDispatcher>();
                await dispatcher.SendAsync(notificationId, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "تعذر إرسال إشعار الخلفية {NotificationId}.", notificationId);
            }
        }
    }
}
