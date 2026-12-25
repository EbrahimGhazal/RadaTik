using RadaTik.ViewModels.Public;

namespace RadaTik.Services.PublicStats;

public interface IPublicLandingStatsService
{
    Task<PublicLandingStatsViewModel> GetAsync(CancellationToken cancellationToken = default);
}
