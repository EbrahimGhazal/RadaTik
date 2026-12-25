namespace RadaTik.Domain.Clients;

/// <summary>قواعد إنشاء/تحديث المشترك المشتركة (بدون I/O).</summary>
public static class ClientProvisioningRules
{
    public const string ActiveConnectionStatus = "مفعل";
    public const string InactiveConnectionStatus = "معطل";

    public static string ConnectionStatusFor(bool isActive) =>
        isActive ? ActiveConnectionStatus : InactiveConnectionStatus;

    public static int? NormalizeReceiverId(int? receiverId) =>
        receiverId is <= 0 ? null : receiverId;

    public static bool ShouldProvisionOnMikroTik(int? mikroTikServerId) =>
        mikroTikServerId.HasValue;

    public static bool ShouldCleanupMikroTikOnFailure(bool mikroTikProvisionSucceeded) =>
        mikroTikProvisionSucceeded;
}
