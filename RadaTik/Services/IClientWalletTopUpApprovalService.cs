using RadaTik.Models;

namespace RadaTik.Services;

public interface IClientWalletTopUpApprovalService
{
    Task<ClientWalletTopUpApprovalResult> ApproveAsync(
        int requestId,
        string processorUserId,
        ClientWalletTopUpRecipientTarget expectedTarget,
        int? collectionPointAccountIdForCpTarget,
        string? adminNotes = null);

    Task<ClientWalletTopUpApprovalResult> RejectAsync(
        int requestId,
        string processorUserId,
        ClientWalletTopUpRecipientTarget expectedTarget,
        int? collectionPointAccountIdForCpTarget,
        string? adminNotes = null);
}
