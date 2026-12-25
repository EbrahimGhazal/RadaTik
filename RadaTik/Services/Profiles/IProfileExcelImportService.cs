using RadaTik.Models;

namespace RadaTik.Services.Profiles;

public sealed class ProfileExcelImportParseResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public int TotalRows { get; init; }
    public int ImportableCount { get; init; }
    public int SkippedCount { get; init; }
    public int FailedCount { get; init; }
    public List<Profile> ProfilesToAdd { get; init; } = [];
    public List<string> Details { get; init; } = [];

    public static ProfileExcelImportParseResult Fail(string message) =>
        new() { Success = false, Message = message };

    public static ProfileExcelImportParseResult FromRows(
        string message,
        int totalRows,
        int skipped,
        int failed,
        List<Profile> profiles,
        List<string> details) =>
        new()
        {
            Success = true,
            Message = message,
            TotalRows = totalRows,
            ImportableCount = profiles.Count,
            SkippedCount = skipped,
            FailedCount = failed,
            ProfilesToAdd = profiles,
            Details = details
        };
}

public sealed class ProfileExcelImportResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public int AddedCount { get; init; }
    public List<string> Details { get; init; } = [];

    public static ProfileExcelImportResult Fail(string message, List<string>? details = null) =>
        new() { Success = false, Message = message, Details = details ?? [] };

    public static ProfileExcelImportResult Ok(string message, int added, List<string>? details = null) =>
        new()
        {
            Success = added > 0,
            Message = message,
            AddedCount = added,
            Details = details ?? []
        };
}

public interface IProfileExcelImportService
{
    byte[] BuildTemplateWorkbook();

    Task<byte[]> BuildExportWorkbookAsync(
        int networkId,
        int? serverId = null,
        CancellationToken ct = default);

    Task<ProfileExcelImportParseResult> ParseAsync(
        Stream fileStream,
        string fileName,
        int networkId,
        int? defaultServerId = null,
        CancellationToken ct = default);

    Task<ProfileExcelImportResult> CommitAsync(
        IReadOnlyList<Profile> profiles,
        decimal vatPercentage,
        CancellationToken ct = default);
}
