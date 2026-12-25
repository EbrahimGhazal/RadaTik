namespace RadaTik.Services.Clients;

public sealed class BulkFreezeClientsResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public int RequestedCount { get; init; }
    public int SucceededCount { get; init; }
    public int FailedCount { get; init; }
    public int NotFoundCount { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

    public static BulkFreezeClientsResult Fail(string message) =>
        new() { Success = false, Message = message };

    public static BulkFreezeClientsResult Ok(
        string message,
        int requested,
        int succeeded,
        int failed,
        int notFound,
        IReadOnlyList<string> errors) =>
        new()
        {
            Success = true,
            Message = message,
            RequestedCount = requested,
            SucceededCount = succeeded,
            FailedCount = failed,
            NotFoundCount = notFound,
            Errors = errors,
        };
}
