namespace RadaTik.Services.NetworkAccess;

public sealed record NetworkAccessServerOption(int Id, string Name, string Host, int NetworkId);

public sealed record MikroTikLiveRow(IReadOnlyDictionary<string, string> Values)
{
    public string Get(string key) => Values.TryGetValue(key, out string? value) ? value : string.Empty;
}

public sealed record MikroTikLiveReadResult(
    bool Succeeded,
    string? Error,
    IReadOnlyList<MikroTikLiveRow> Rows);

public sealed record NetworkAccessOperationResult(bool Success, string Message);
