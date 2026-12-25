namespace RadaTik.Services.Profiles;

public sealed class ProfileSubscriberVisibilityResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public int UpdatedCount { get; init; }
    public bool? Visible { get; init; }

    public static ProfileSubscriberVisibilityResult Fail(string message) =>
        new() { Success = false, Message = message };

    public static ProfileSubscriberVisibilityResult Ok(int updated, bool visible, string message) =>
        new()
        {
            Success = true,
            UpdatedCount = updated,
            Visible = visible,
            Message = message
        };
}

public interface IProfileSubscriberVisibilityService
{
    Task<ProfileSubscriberVisibilityResult> ToggleAsync(
        int networkId,
        int profileId,
        CancellationToken ct = default);

    Task<ProfileSubscriberVisibilityResult> SetVisibilityAsync(
        int networkId,
        IReadOnlyList<int> profileIds,
        bool visible,
        CancellationToken ct = default);
}
