namespace RadaTik.Services.Traffic;

/// <summary>
/// يحدّث استهلاك التحميل اليومي لكل المشتركين في الخلفية دون انتظار فتح الحساب.
/// </summary>
public sealed class ClientDownloadUsageSamplerWorker : BackgroundService
{
    public static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(20);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ClientDownloadUsageSamplerWorker> _logger;
    private readonly SemaphoreSlim _runLock = new(1, 1);

    public ClientDownloadUsageSamplerWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<ClientDownloadUsageSamplerWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("بدء خدمة احتساب استهلاك المشتركين اليومي في الخلفية");

        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            if (await _runLock.WaitAsync(0, stoppingToken))
            {
                try
                {
                    using IServiceScope scope = _scopeFactory.CreateScope();
                    ClientDownloadUsageSampler sampler =
                        scope.ServiceProvider.GetRequiredService<ClientDownloadUsageSampler>();
                    await sampler.SampleAllAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "فشل احتساب استهلاك المشتركين في الخلفية");
                }
                finally
                {
                    _runLock.Release();
                }
            }

            try
            {
                await Task.Delay(ResolveInterval(), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private TimeSpan ResolveInterval()
    {
        int minutes = _configuration.GetValue("Traffic:ClientDownloadSampleIntervalMinutes", 5);
        return TimeSpan.FromMinutes(Math.Clamp(minutes, 2, 30));
    }
}
