namespace RadaTik.Services.Notifications;

public sealed class NotificationAcceptRejectCapabilities
{
    public bool CanAccept { get; init; }
    public bool CanReject { get; init; }
    public string Confirm { get; init; } = "قبول هذا الطلب؟";
    public string AcceptLabel { get; init; } = "قبول الطلب";
    public string RejectLabel { get; init; } = "رفض الطلب";
}

public sealed class NotificationRequestDecisionResult
{
    public string? SuccessMessage { get; init; }
    public string? ErrorMessage { get; init; }
    public string? InfoMessage { get; init; }

    public static NotificationRequestDecisionResult Success(string message) =>
        new() { SuccessMessage = message };

    public static NotificationRequestDecisionResult Error(string message) =>
        new() { ErrorMessage = message };

    public static NotificationRequestDecisionResult Info(string message) =>
        new() { InfoMessage = message };
}
