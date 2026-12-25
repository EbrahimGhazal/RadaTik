using Microsoft.AspNetCore.Http;
using RadaTik.Models;
using RadaTik.ViewModels.ClientPortal;

namespace RadaTik.Services.Clients;

public sealed class ClientPortalTopUpSubmitCommand
{
    public required Client Client { get; init; }
    public required int NetworkId { get; init; }
    public required string RequestedByUserId { get; init; }
    public required ClientWalletTopUpRecipientTarget RecipientTarget { get; init; }
    public int? TargetCollectionPointAccountId { get; init; }
    public required decimal Amount { get; init; }
    public required int PaymentMethodId { get; init; }
    public string? ReferenceNumber { get; init; }
    public string? Notes { get; init; }
    public IFormFile? ReceiptImage { get; init; }
    public required string WebRootPath { get; init; }
}

public sealed class ClientPortalTopUpSubmitOutcome
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
    public Dictionary<string, string> FieldErrors { get; init; } = new();
    public ClientPortalTopUpRequestViewModel? RedisplayModel { get; init; }

    public static ClientPortalTopUpSubmitOutcome Ok() => new() { Success = true };

    public static ClientPortalTopUpSubmitOutcome Fail(
        string? errorMessage = null,
        Dictionary<string, string>? fieldErrors = null,
        ClientPortalTopUpRequestViewModel? redisplay = null) =>
        new()
        {
            Success = false,
            ErrorMessage = errorMessage,
            FieldErrors = fieldErrors ?? new Dictionary<string, string>(),
            RedisplayModel = redisplay
        };
}
