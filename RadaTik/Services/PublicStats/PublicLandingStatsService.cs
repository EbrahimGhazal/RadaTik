using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.ViewModels.Public;

namespace RadaTik.Services.PublicStats;

public sealed class PublicLandingStatsService(
    ApplicationDbContext db,
    IPublicStatsService publicStats,
    IConfiguration configuration,
    ILogger<PublicLandingStatsService> logger) : IPublicLandingStatsService
{
    public async Task<PublicLandingStatsViewModel> GetAsync(CancellationToken cancellationToken = default)
    {
        long visitors = await publicStats.GetAsync(PublicStatsKeys.SiteVisitors, cancellationToken);
        long clientDownloads = await publicStats.GetAsync(PublicStatsKeys.ClientDownloads, cancellationToken);
        long collectionDownloads = await publicStats.GetAsync(PublicStatsKeys.CollectionDownloads, cancellationToken);
        long employeeDownloads = await publicStats.GetAsync(PublicStatsKeys.EmployeeDownloads, cancellationToken);
        long companyDownloads = await publicStats.GetAsync(PublicStatsKeys.CompanyDownloads, cancellationToken);

        int companies = 0;
        int subscribers = 0;
        try
        {
            companies = await db.Networks.AsNoTracking()
                .CountAsync(
                    n => n.ParentNetworkId == null && n.Status == NetworkStatus.Active,
                    cancellationToken);

            subscribers = await db.Clients.AsNoTracking()
                .CountAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر قراءة إحصائيات الشركات/المشتركين للصفحة العامة");
        }

        decimal? ratingAverage = configuration.GetValue<decimal?>("PublicLanding:RatingAverage");
        int? ratingCount = configuration.GetValue<int?>("PublicLanding:RatingCount");
        if (ratingAverage is null or <= 0 or > 5)
        {
            ratingAverage = null;
            ratingCount = null;
        }

        return new PublicLandingStatsViewModel
        {
            Visitors = visitors,
            Companies = companies,
            Subscribers = subscribers,
            AppDownloads = clientDownloads + collectionDownloads + employeeDownloads + companyDownloads,
            RatingAverage = ratingAverage,
            RatingCount = ratingCount is > 0 ? ratingCount : null
        };
    }
}
