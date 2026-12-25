using RadaTik.Models;

namespace RadaTik.Services.Clients;

public sealed class TemporarySpeedScheduleResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public int ScheduledCount { get; init; }
    public int RevertedCount { get; init; }
    public int FailedCount { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

    public static TemporarySpeedScheduleResult Ok(string message, int scheduled = 0, int reverted = 0) =>
        new() { Success = true, Message = message, ScheduledCount = scheduled, RevertedCount = reverted };

    public static TemporarySpeedScheduleResult Fail(string message, IEnumerable<string>? errors = null) =>
        new()
        {
            Success = false,
            Message = message,
            Errors = errors?.ToArray() ?? Array.Empty<string>()
        };
}

public sealed class TemporarySpeedActiveItem
{
    public int ClientId { get; init; }
    public int ScheduleId { get; init; }
    public int OriginalProfileId { get; init; }
    public int TemporaryProfileId { get; init; }
    public string? TemporaryProfileName { get; init; }
    public DateTime EndsAt { get; init; }
}

public interface ITemporarySpeedScheduleService
{
    Task<TemporarySpeedScheduleResult> ScheduleAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        int temporaryProfileId,
        DateTime endsAt,
        string? createdByUserId,
        string? notes,
        bool replaceExisting = true,
        CancellationToken ct = default);

    Task<TemporarySpeedScheduleResult> RevertNowAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        bool markCancelled,
        CancellationToken ct = default);

    Task<int> ProcessDueRevertsAsync(CancellationToken ct = default);

    /// <summary>
    /// يلغي الجداول النشطة. إن وُجد keepIfTemporaryProfileId تُستثنى الجداول التي تطابق هذا البروفايل المؤقت
    /// (لتجنب إلغاء الجدولة التي طبّقناها للتو عبر BulkChangeProfile).
    /// </summary>
    Task CancelActiveForClientsAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        string? reason,
        int? keepIfTemporaryProfileId = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<TemporarySpeedActiveItem>> GetActiveForNetworkAsync(
        int networkId,
        CancellationToken ct = default);
}
