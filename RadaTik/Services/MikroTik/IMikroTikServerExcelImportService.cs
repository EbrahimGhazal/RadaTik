using RadaTik.Models;

namespace RadaTik.Services.MikroTik;

public sealed class MikroTikServerExcelImportParseResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public int TotalRows { get; init; }
    public int ImportableCount { get; init; }
    public int SkippedCount { get; init; }
    public int FailedCount { get; init; }
    public List<MikroTikServer> ServersToAdd { get; init; } = [];
    public List<string> Details { get; init; } = [];

    public static MikroTikServerExcelImportParseResult Fail(string message) =>
        new() { Success = false, Message = message };

    public static MikroTikServerExcelImportParseResult FromRows(
        string message,
        int totalRows,
        int skipped,
        int failed,
        List<MikroTikServer> servers,
        List<string> details) =>
        new()
        {
            Success = true,
            Message = message,
            TotalRows = totalRows,
            ImportableCount = servers.Count,
            SkippedCount = skipped,
            FailedCount = failed,
            ServersToAdd = servers,
            Details = details
        };
}

public sealed class MikroTikServerExcelImportResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public int AddedCount { get; init; }
    public int ChargeableCount { get; init; }
    public decimal ChargedAmountSyp { get; init; }
    public List<string> Details { get; init; } = [];

    public static MikroTikServerExcelImportResult Fail(string message, List<string>? details = null) =>
        new() { Success = false, Message = message, Details = details ?? [] };

    public static MikroTikServerExcelImportResult Ok(
        string message,
        int added,
        int chargeable,
        decimal chargedAmount,
        List<string>? details = null) =>
        new()
        {
            Success = added > 0,
            Message = message,
            AddedCount = added,
            ChargeableCount = chargeable,
            ChargedAmountSyp = chargedAmount,
            Details = details ?? []
        };
}

public interface IMikroTikServerExcelImportService
{
    byte[] BuildTemplateWorkbook();

    Task<byte[]> BuildExportWorkbookAsync(
        IReadOnlyCollection<int> networkIds,
        CancellationToken ct = default);

    Task<MikroTikServerExcelImportParseResult> ParseAsync(
        Stream fileStream,
        string fileName,
        int networkId,
        CancellationToken ct = default);

    Task<MikroTikServerExcelImportResult> CommitAsync(
        IReadOnlyList<MikroTikServer> servers,
        int networkId,
        string actorUserId,
        CancellationToken ct = default);
}
