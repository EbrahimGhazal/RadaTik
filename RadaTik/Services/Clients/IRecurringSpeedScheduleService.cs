namespace RadaTik.Services.Clients;

public sealed class RecurringSpeedScheduleResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public int ScheduledCount { get; init; }
    public int CancelledCount { get; init; }
    public int AppliedCount { get; init; }
    public int RevertedCount { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

    public static RecurringSpeedScheduleResult Ok(
        string message,
        int scheduled = 0,
        int cancelled = 0,
        int applied = 0,
        int reverted = 0) =>
        new()
        {
            Success = true,
            Message = message,
            ScheduledCount = scheduled,
            CancelledCount = cancelled,
            AppliedCount = applied,
            RevertedCount = reverted
        };

    public static RecurringSpeedScheduleResult Fail(string message, IEnumerable<string>? errors = null) =>
        new()
        {
            Success = false,
            Message = message,
            Errors = errors?.ToArray() ?? Array.Empty<string>()
        };
}

public sealed class RecurringSpeedActiveItem
{
    public int ClientId { get; init; }
    public int ScheduleId { get; init; }
    public int ScheduledProfileId { get; init; }
    public string? ScheduledProfileName { get; init; }
    public int DaysOfWeekMask { get; init; }
    public TimeSpan WindowStart { get; init; }
    public TimeSpan WindowEnd { get; init; }
    public DateTime ValidFrom { get; init; }
    public DateTime ValidTo { get; init; }
    public bool IsCurrentlyApplied { get; init; }
    public string WindowDisplay { get; init; } = "";
    public string DaysDisplay { get; init; } = "";
}

public interface IRecurringSpeedScheduleService
{
    Task<RecurringSpeedScheduleResult> ScheduleAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        int scheduledProfileId,
        int daysOfWeekMask,
        TimeSpan windowStart,
        TimeSpan windowEnd,
        DateTime validFrom,
        DateTime validTo,
        string? createdByUserId,
        string? notes,
        bool replaceExisting = true,
        CancellationToken ct = default);

    Task<RecurringSpeedScheduleResult> CancelAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        bool revertIfApplied = true,
        CancellationToken ct = default);

    Task CancelActiveForClientsAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        string? reason,
        int? keepIfScheduledProfileId = null,
        CancellationToken ct = default);

    Task<(int Applied, int Reverted, int Completed)> ProcessTickAsync(CancellationToken ct = default);

    Task<IReadOnlyList<RecurringSpeedActiveItem>> GetActiveForNetworkAsync(
        int networkId,
        CancellationToken ct = default);
}
