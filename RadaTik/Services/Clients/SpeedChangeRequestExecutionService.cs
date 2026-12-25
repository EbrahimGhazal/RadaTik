using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

public sealed class SpeedChangeRequestExecutionService(
    ApplicationDbContext db,
    IClientMikroTikLifecycleService lifecycle,
    ILogger<SpeedChangeRequestExecutionService> logger) : ISpeedChangeRequestExecutionService
{
    public async Task<SpeedChangeExecutionResult> ApproveAsync(
        int requestId,
        string actorUserId,
        string? adminNotes,
        bool applyNow,
        CancellationToken ct = default)
    {
        SpeedChangeRequest? request = await db.SpeedChangeRequests
            .Include(r => r.Client)
            .Include(r => r.RequestedProfile)
            .FirstOrDefaultAsync(r => r.Id == requestId, ct);

        if (request == null)
        {
            return new SpeedChangeExecutionResult(false, "طلب تغيير السرعة غير موجود.");
        }

        if (request.Status != SpeedChangeRequestStatus.Pending)
        {
            return new SpeedChangeExecutionResult(false, "لا يمكن الموافقة على طلب غير معلّق.");
        }

        string? notes = string.IsNullOrWhiteSpace(adminNotes) ? null : adminNotes.Trim();
        DateTime now = DateTime.Now;

        if (!applyNow)
        {
            request.Status = SpeedChangeRequestStatus.Approved;
            request.ProcessedDate = now;
            request.ProcessedById = actorUserId;
            if (notes != null)
            {
                request.AdminNotes = notes;
            }

            await db.SaveChangesAsync(ct);
            logger.LogInformation("تمت الموافقة على طلب تغيير السرعة #{RequestId} دون تنفيذ فوري", requestId);
            return new SpeedChangeExecutionResult(
                true,
                "تمت الموافقة. بقي تنفيذ التغيير على المشترك خطوة منفصلة.",
                SpeedChangeRequestStatus.Approved);
        }

        return await ApplyAndMarkImplementedAsync(request, actorUserId, notes, now, ct);
    }

    public async Task<SpeedChangeExecutionResult> ImplementAsync(
        int requestId,
        string actorUserId,
        CancellationToken ct = default)
    {
        SpeedChangeRequest? request = await db.SpeedChangeRequests
            .Include(r => r.Client)
            .Include(r => r.RequestedProfile)
            .FirstOrDefaultAsync(r => r.Id == requestId, ct);

        if (request == null)
        {
            return new SpeedChangeExecutionResult(false, "طلب تغيير السرعة غير موجود.");
        }

        if (request.Status is not (SpeedChangeRequestStatus.Approved or SpeedChangeRequestStatus.Pending))
        {
            return new SpeedChangeExecutionResult(false, "لا يمكن تنفيذ هذا الطلب في حالته الحالية.");
        }

        return await ApplyAndMarkImplementedAsync(
            request,
            actorUserId,
            adminNotes: null,
            DateTime.Now,
            ct);
    }

    private async Task<SpeedChangeExecutionResult> ApplyAndMarkImplementedAsync(
        SpeedChangeRequest request,
        string actorUserId,
        string? adminNotes,
        DateTime now,
        CancellationToken ct)
    {
        Client? client = request.Client
            ?? await db.Clients.FirstOrDefaultAsync(c => c.Id == request.ClientId, ct);

        if (client == null)
        {
            return new SpeedChangeExecutionResult(false, "المشترك المرتبط بالطلب غير موجود.");
        }

        if (!client.NetworkId.HasValue || client.NetworkId.Value <= 0)
        {
            return new SpeedChangeExecutionResult(false, "المشترك غير مرتبط بشبكة؛ تعذر تطبيق الباقة.");
        }

        if (!client.MikroTikServerId.HasValue || client.MikroTikServerId.Value <= 0)
        {
            return new SpeedChangeExecutionResult(false, "المشترك غير مرتبط بسيرفر MikroTik؛ عيّن السيرفر أولاً.");
        }

        Profile? requested = request.RequestedProfile
            ?? await db.Profiles.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.RequestedProfileId, ct);

        if (requested == null || !requested.IsActive)
        {
            return new SpeedChangeExecutionResult(false, "الباقة المطلوبة غير موجودة أو غير نشطة.");
        }

        // لا نعدّل حالة الطلب قبل BulkChange لأن SaveChanges داخلها قد تثبت حالة خاطئة عند الفشل.
        try
        {
            BulkChangeProfileResult change = await lifecycle.BulkChangeProfileAsync(
                client.NetworkId.Value,
                [client.Id],
                request.RequestedProfileId,
                ct: ct);

            if (!change.Success)
            {
                logger.LogWarning(
                    "فشل تطبيق باقة طلب السرعة #{RequestId}: {Message}",
                    request.Id,
                    change.Message);
                return new SpeedChangeExecutionResult(
                    false,
                    string.IsNullOrWhiteSpace(change.Message)
                        ? "تعذر تطبيق الباقة على المشترك."
                        : change.Message);
            }

            SpeedChangeRequest tracked = await db.SpeedChangeRequests
                .FirstAsync(r => r.Id == request.Id, ct);

            tracked.Status = SpeedChangeRequestStatus.Implemented;
            tracked.ImplementedDate = now;
            tracked.ImplementedById = actorUserId;
            tracked.ProcessedDate ??= now;
            tracked.ProcessedById ??= actorUserId;
            if (!string.IsNullOrWhiteSpace(adminNotes))
            {
                tracked.AdminNotes = adminNotes;
            }

            await db.SaveChangesAsync(ct);

            string profileName = requested.Name ?? change.ProfileName ?? "الباقة المطلوبة";
            logger.LogInformation(
                "تم تطبيق طلب تغيير السرعة #{RequestId} للمشترك {ClientId} إلى {Profile}",
                request.Id,
                client.Id,
                profileName);

            return new SpeedChangeExecutionResult(
                true,
                $"تمت الموافقة وتطبيق السرعة على المشترك ({profileName}). تتم مزامنة MikroTik تلقائياً.",
                SpeedChangeRequestStatus.Implemented);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "خطأ أثناء تطبيق طلب تغيير السرعة #{RequestId}", request.Id);
            return new SpeedChangeExecutionResult(false, $"خطأ في تطبيق التغيير: {ex.Message}");
        }
    }
}
