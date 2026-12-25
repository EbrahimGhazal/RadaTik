using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class SocialPostComposeRequest
{
    public required int NetworkId { get; init; }
    public required string CompanyName { get; init; }
    public required string Headline { get; init; }
    public string? Subheadline { get; init; }
    public string? BadgeText { get; init; }
    public string? FooterNote { get; init; }
    public IReadOnlyList<string> BodyLines { get; init; } = [];
    public SocialPostKind Kind { get; init; } = SocialPostKind.General;
    public string? NetworkLogoRelativePath { get; init; }
    public SocialPostFormat Format { get; init; } = SocialPostFormat.Square1080;
    public SocialPostTheme Theme { get; init; } = SocialPostTheme.Light;
}

public sealed class SocialPostComposeResult
{
    public required string ImageRelativePath { get; init; }
    public required string AbsolutePath { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
}

public interface ISocialPostComposerService
{
    Task<SocialPostComposeResult> ComposeAsync(SocialPostComposeRequest request, CancellationToken ct = default);
}
