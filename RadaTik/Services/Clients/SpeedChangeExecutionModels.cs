using RadaTik.Models;

namespace RadaTik.Services.Clients;

public sealed record SpeedChangeExecutionResult(
    bool Success,
    string Message,
    SpeedChangeRequestStatus? NewStatus = null);

public interface ISpeedChangeRequestExecutionService
{
    /// <summary>
    /// الموافقة على طلب تغيير السرعة. عند <paramref name="applyNow"/> يتم تحديث باقة المشترك
    /// ومزامنة MikroTik فوراً ووضع الطلب في حالة Implemented.
    /// </summary>
    Task<SpeedChangeExecutionResult> ApproveAsync(
        int requestId,
        string actorUserId,
        string? adminNotes,
        bool applyNow,
        CancellationToken ct = default);

    /// <summary>
    /// تنفيذ طلب موافق عليه مسبقاً (تحديث الباقة + MikroTik).
    /// </summary>
    Task<SpeedChangeExecutionResult> ImplementAsync(
        int requestId,
        string actorUserId,
        CancellationToken ct = default);
}
