using RadaTik.Models;

namespace RadaTik.Services.MikroTik;

public sealed class MikroTikServerDeletePreview
{
    public required MikroTikServer Server { get; init; }
    public int LinkedClientCount { get; init; }
    public int LinkedProfileCount { get; init; }
    public IReadOnlyList<MikroTikServer> ReplacementServers { get; init; } = [];
}

public sealed class MikroTikServerUpdateResult
{
    public bool Success { get; init; }
    public bool NotFound { get; init; }
    public bool DuplicateEndpoint { get; init; }
    public bool ConcurrencyConflict { get; init; }
    public string? ErrorMessage { get; init; }

    public static MikroTikServerUpdateResult Ok() => new() { Success = true };
    public static MikroTikServerUpdateResult Missing() => new() { NotFound = true };
    public static MikroTikServerUpdateResult Duplicate() =>
        new() { DuplicateEndpoint = true, ErrorMessage = "يوجد بالفعل خادم بنفس اسم المضيف ونفس المنفذ في هذه الشبكة. غيّر المضيف أو المنفذ." };
    public static MikroTikServerUpdateResult Fail(string message, bool concurrency = false) =>
        new() { ErrorMessage = message, ConcurrencyConflict = concurrency };
}

public sealed class MikroTikServerDeactivateResult
{
    public bool Success { get; init; }
    public bool NotFound { get; init; }

    public static MikroTikServerDeactivateResult Ok() => new() { Success = true };
    public static MikroTikServerDeactivateResult Missing() => new() { NotFound = true };
}
