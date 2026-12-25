using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace RadaTik.Services.CustomerService;

/// <summary>حملات انقطاع استباقية + ملخص يومي لخدمة العملاء.</summary>
public sealed class CustomerServiceProactiveBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<CustomerServiceProactiveBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(50), stoppingToken);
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
                ICustomerServiceOpsService ops = scope.ServiceProvider.GetRequiredService<ICustomerServiceOpsService>();
                await ops.RunBackgroundCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Customer service proactive cycle failed.");
            }

            try
            {
                // كل 15 دقيقة حتى يُحترم وقت الإرسال الذي يحدّده مدير الشبكة بدقة أفضل.
                await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
