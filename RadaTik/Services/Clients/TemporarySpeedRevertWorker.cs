namespace RadaTik.Services.Clients;

/// <summary>
/// يستعيد السرعة الأصلية عند انتهاء جدولة السرعة المؤقتة.
/// </summary>
public sealed class TemporarySpeedRevertWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TemporarySpeedRevertWorker> _logger;
    private readonly TimeSpan _interval = TimeSpan.FromMinutes(1);

    public TemporarySpeedRevertWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<TemporarySpeedRevertWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("TemporarySpeedRevertWorker started");

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using IServiceScope scope = _scopeFactory.CreateScope();
                ITemporarySpeedScheduleService service =
                    scope.ServiceProvider.GetRequiredService<ITemporarySpeedScheduleService>();
                int reverted = await service.ProcessDueRevertsAsync(stoppingToken);
                if (reverted > 0)
                {
                    _logger.LogInformation(
                        "TemporarySpeedRevertWorker restored {Count} client profile(s)",
                        reverted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "TemporarySpeedRevertWorker tick failed");
            }

            try
            {
                await Task.Delay(_interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("TemporarySpeedRevertWorker stopped");
    }
}
