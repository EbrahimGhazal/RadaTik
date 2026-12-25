namespace RadaTik.Services.Clients;

/// <summary>
/// يطبّق/يستعيد بروفايل الجدولة الدورية حسب نافذة الأيام والساعات.
/// </summary>
public sealed class RecurringSpeedWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RecurringSpeedWorker> _logger;
    private readonly TimeSpan _interval = TimeSpan.FromMinutes(1);

    public RecurringSpeedWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<RecurringSpeedWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("RecurringSpeedWorker started");

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(70), stoppingToken);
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
                IRecurringSpeedScheduleService service =
                    scope.ServiceProvider.GetRequiredService<IRecurringSpeedScheduleService>();
                (int applied, int reverted, int completed) = await service.ProcessTickAsync(stoppingToken);
                if (applied + reverted + completed > 0)
                {
                    _logger.LogInformation(
                        "RecurringSpeedWorker tick applied={Applied} reverted={Reverted} completed={Completed}",
                        applied,
                        reverted,
                        completed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "RecurringSpeedWorker tick failed");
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

        _logger.LogInformation("RecurringSpeedWorker stopped");
    }
}
