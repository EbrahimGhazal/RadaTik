using RadaTik.Domain.MikroTikProgramming;
using RadaTik.Models;

namespace RadaTik.Services.MikroTikProgramming;

public interface IMikroTikProgrammingService
{
    Task<int> ResolveCompanyNetworkIdAsync(int userNetworkId, CancellationToken ct = default);

    Task<bool> HasActiveSubscriptionAsync(int companyNetworkId, CancellationToken ct = default);

    Task<IReadOnlyList<SpeedProfileIntent>> LoadCompanyProfilesAsync(int companyNetworkId, CancellationToken ct = default);

    MikroTikProgramIntent CreateDefaultIntent(string scenarioKey);

    Task<MikroTikProgramProject> SaveGeneratedAsync(
        int companyNetworkId,
        string userId,
        MikroTikProgramIntent intent,
        int? projectId,
        CancellationToken ct = default);

    Task<IReadOnlyList<MikroTikProgramProject>> ListAsync(int companyNetworkId, CancellationToken ct = default);

    Task<MikroTikProgramProject?> GetAsync(int companyNetworkId, int projectId, CancellationToken ct = default);

    Task<bool> DeleteAsync(int companyNetworkId, int projectId, CancellationToken ct = default);
}
