namespace RadaTik.Services.CollectionPoint;

public sealed class CollectionPointTopUpApprovalResult
{
    public bool Success { get; init; }
    public bool NotFound { get; init; }
    public string? ErrorMessage { get; init; }
    public string? InfoMessage { get; init; }
    public decimal? Amount { get; init; }
    public string? CollectionPointUserName { get; init; }

    public static CollectionPointTopUpApprovalResult Ok(decimal amount, string? userName = null) =>
        new() { Success = true, Amount = amount, CollectionPointUserName = userName };

    public static CollectionPointTopUpApprovalResult Fail(string message) =>
        new() { Success = false, ErrorMessage = message };

    public static CollectionPointTopUpApprovalResult Info(string message) =>
        new() { Success = false, InfoMessage = message };

    public static CollectionPointTopUpApprovalResult Missing() =>
        new() { Success = false, NotFound = true, ErrorMessage = "الطلب غير موجود." };
}
