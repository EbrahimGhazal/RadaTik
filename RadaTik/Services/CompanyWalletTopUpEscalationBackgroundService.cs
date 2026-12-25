using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services;

/// <summary>
/// يرسل تذكيراً دورياً لمدير/موظف النظام عند بقاء طلب تغذية شركة معلّقاً أطول من عتبة SLA.
/// </summary>
public sealed class CompanyWalletTopUpEscalationBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CompanyWalletTopUpEscalationBackgroundService> _logger;

    public CompanyWalletTopUpEscalationBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<CompanyWalletTopUpEscalationBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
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
                await EscalateAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Company wallet top-up escalation cycle failed.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task EscalateAsync(CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        IRequestNotificationService notifications =
            scope.ServiceProvider.GetRequiredService<IRequestNotificationService>();

        DateTime now = DateTime.Now;
        DateTime cutoff = now - CompanyWalletFundingSla.PendingEscalationAfter;

        List<NetworkTopUpRequest> overdue = await db.NetworkTopUpRequests
            .AsNoTracking()
            .Include(r => r.Network)
            .Include(r => r.PaymentMethod)
            .Where(r =>
                r.Status == NetworkTopUpRequestStatus.Pending &&
                r.RequestedAt <= cutoff)
            .OrderBy(r => r.RequestedAt)
            .Take(100)
            .ToListAsync(ct);

        foreach (NetworkTopUpRequest req in overdue)
        {
            ct.ThrowIfCancellationRequested();
            string waiting = CompanyWalletFundingSla.FormatWaitingAge(req.RequestedAt, now);
            await notifications.NotifyCompanyWalletTopUpRequestOverdueAsync(
                req,
                req.Network?.Name,
                waiting);
        }

        if (overdue.Count > 0)
        {
            _logger.LogInformation(
                "Escalated {Count} overdue company wallet top-up request(s).",
                overdue.Count);
        }
    }
}
