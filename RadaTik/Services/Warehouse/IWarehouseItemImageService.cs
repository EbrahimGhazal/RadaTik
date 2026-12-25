using Microsoft.AspNetCore.Http;
using RadaTik.Domain.Common;

namespace RadaTik.Services.Warehouse;

public interface IWarehouseItemImageService
{
    int MaxImages { get; }

    Task<IReadOnlyDictionary<int, string>> GetCoverPathsAsync(int companyNetworkId, CancellationToken ct = default);

    Task<ServiceResult<string>> AddAsync(
        int companyNetworkId,
        int itemId,
        IReadOnlyList<IFormFile>? files,
        string? userId,
        CancellationToken ct = default);

    Task<ServiceResult> DeleteAsync(int companyNetworkId, int itemId, int imageId, CancellationToken ct = default);
}
