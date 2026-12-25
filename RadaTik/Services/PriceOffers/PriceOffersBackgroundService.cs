using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace RadaTik.Services.PriceOffers;

/// <summary>إغلاق تلقائي لعروض الأسعار بعد تاريخ الانتهاء.</summary>
public sealed class PriceOffersBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<PriceOffersBackgroundService> logger) : BackgroundService
{
    private readonly TimeSpan _interval = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Price offers automation worker started");

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using IServiceScope scope = scopeFactory.CreateScope();
                ICompanyPriceOfferService offers =
                    scope.ServiceProvider.GetRequiredService<ICompanyPriceOfferService>();

                PriceOfferAutomationBatchResult result = await offers.CloseExpiredOffersAsync(stoppingToken);
                if (result.ClosedCount > 0 || result.FailedCount > 0)
                {
                    logger.LogInformation(
                        "Price offers auto-close: closed={Closed}, failed={Failed}",
                        result.ClosedCount,
                        result.FailedCount);
                }

                int notified = await offers.EnsureClientOfferNotificationsAsync(stoppingToken);
                if (notified > 0)
                {
                    logger.LogInformation("Price offers client notifications created={Count}", notified);
                }

                IClientPriceOfferJoinService joinService =
                    scope.ServiceProvider.GetRequiredService<IClientPriceOfferJoinService>();
                int activated = await joinService.ProcessScheduledJoinsAsync(stoppingToken);
                if (activated > 0)
                {
                    logger.LogInformation("Price offer scheduled joins activated={Count}", activated);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Price offers auto-close cycle failed");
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

        logger.LogInformation("Price offers automation worker stopped");
    }
}
