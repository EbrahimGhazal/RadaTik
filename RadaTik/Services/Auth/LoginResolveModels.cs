using RadaTik.Models;

namespace RadaTik.Services.Auth;

public sealed class LoginSubscriptionCandidate
{
    public int ClientId { get; init; }
    public string? ApplicationUserId { get; init; }
    public string? PortalUserName { get; init; }
    public string? PppoeUserName { get; init; }
    public string? DisplayName { get; init; }
    public string? NetworkName { get; init; }
    public string? CompanyName { get; init; }
    public string? ProfileName { get; init; }
    public DateTime? AccountExpirationDate { get; init; }
}

public sealed class LoginResolveResult
{
    public ApplicationUser? User { get; init; }
    public IReadOnlyList<LoginSubscriptionCandidate> Candidates { get; init; } =
        Array.Empty<LoginSubscriptionCandidate>();

    public bool IsAmbiguous => Candidates.Count > 1;

    public static LoginResolveResult Single(ApplicationUser user) =>
        new() { User = user };

    public static LoginResolveResult Ambiguous(IReadOnlyList<LoginSubscriptionCandidate> candidates) =>
        new() { Candidates = candidates };

    public static LoginResolveResult NotFound() => new();
}
