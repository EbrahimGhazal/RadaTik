namespace RadaTik.Services.CollectionPoint;

public interface ICollectionPointTopUpApprovalService
{
    Task<CollectionPointTopUpApprovalResult> ApproveSystemAdminAsync(
        int requestId,
        string processorUserId,
        string? adminNotes = null,
        CancellationToken ct = default);

    Task<CollectionPointTopUpApprovalResult> RejectSystemAdminAsync(
        int requestId,
        string processorUserId,
        string? adminNotes = null,
        CancellationToken ct = default);
}
