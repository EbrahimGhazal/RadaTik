using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class SocialPostCopyRequest
{
    public required int NetworkId { get; init; }
    public required string CompanyName { get; init; }
    public required SocialPostKind Kind { get; init; }
    public required string Topic { get; init; }
    public string? Detail { get; init; }
    public IReadOnlyList<string> PackageLines { get; init; } = [];
}

public sealed class SocialPostCopyResult
{
    public required string Headline { get; init; }
    public required string Caption { get; init; }
    public string? Subheadline { get; init; }
    public string? Hashtags { get; init; }
    public string? BadgeText { get; init; }
    public IReadOnlyList<string> BodyLines { get; init; } = [];
    public string? FooterNote { get; init; }
}

public interface ISocialPostCopyWriter
{
    Task<SocialPostCopyResult> WriteAsync(SocialPostCopyRequest request, CancellationToken ct = default);
}
