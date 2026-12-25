using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class CreateSocialPostCommand
{
    public required int NetworkId { get; init; }
    public int? AiAgentId { get; init; }
    public int? ConversationId { get; init; }
    public required string Topic { get; init; }
    public string? Detail { get; init; }
    public string? Headline { get; init; }
    public string? Caption { get; init; }
    public string? Hashtags { get; init; }
    public string? Subheadline { get; init; }
    public SocialPostKind Kind { get; init; } = SocialPostKind.General;
    public SocialPostPlatform Platform { get; init; } = SocialPostPlatform.General;
    public SocialPostFormat Format { get; init; } = SocialPostFormat.Square1080;
    public SocialPostTheme Theme { get; init; } = SocialPostTheme.Light;
}

public interface ICustomerServiceSocialPostService
{
    Task<CustomerServiceSocialPost> CreateDraftAsync(CreateSocialPostCommand command, CancellationToken ct = default);

    Task<IReadOnlyList<CustomerServiceSocialPost>> ListAsync(
        int networkId,
        SocialPostStatus? status = null,
        CancellationToken ct = default);

    Task<CustomerServiceSocialPost?> GetAsync(int networkId, int postId, CancellationToken ct = default);

    Task<bool> SetStatusAsync(
        int networkId,
        int postId,
        SocialPostStatus status,
        CancellationToken ct = default);

    Task<bool> DeleteAsync(int networkId, int postId, CancellationToken ct = default);
}
