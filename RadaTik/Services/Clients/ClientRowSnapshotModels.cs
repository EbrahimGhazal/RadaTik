namespace RadaTik.Services.Clients;

public sealed class ClientRowSnapshotItem
{
    public int Id { get; init; }
    public bool IsActive { get; init; }
    public bool IsPending { get; init; }
    public string? ConnectionStatus { get; init; }
    public string ProfileName { get; init; } = "غير محدد";
    public string ExpirationDisplay { get; init; } = "-";
    public string LastRenewalDisplay { get; init; } = "-";
    public string? RemainingText { get; init; }
    public string? RemainingTitle { get; init; }
    public string? RemainingTone { get; init; }
    public bool RemainingUsesClock { get; init; }
}
