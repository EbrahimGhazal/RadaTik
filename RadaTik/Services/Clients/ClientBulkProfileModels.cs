namespace RadaTik.Services.Clients;

public sealed class BulkChangeProfileResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public int UpdatedCount { get; init; }
    public int RequestedCount { get; init; }
    public int SyncedCount { get; init; }
    public int SyncFailedCount { get; init; }
    public int? ServerId { get; init; }
    public string? ProfileName { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

    public static BulkChangeProfileResult Fail(string message) =>
        new() { Success = false, Message = message };

    public static BulkChangeProfileResult Ok(
        int requested,
        int updated,
        int synced,
        int syncFailed,
        int serverId,
        string profileName,
        string message,
        IReadOnlyList<string>? errors = null) =>
        new()
        {
            Success = true,
            RequestedCount = requested,
            UpdatedCount = updated,
            SyncedCount = synced,
            SyncFailedCount = syncFailed,
            ServerId = serverId,
            ProfileName = profileName,
            Message = message,
            Errors = errors ?? Array.Empty<string>()
        };
}
