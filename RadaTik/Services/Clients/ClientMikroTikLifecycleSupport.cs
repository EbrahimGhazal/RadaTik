using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

/// <summary>مشتركات تحميل المشترك وإعادة التفعيل بعد تجديد/تعيين انتهاء.</summary>
internal static class ClientMikroTikLifecycleSupport
{
    public static async Task<Client?> LoadClientAsync(
        ApplicationDbContext db,
        int clientId,
        int networkId,
        CancellationToken ct)
    {
        Client? client = await db.Clients
            .Where(c => c.NetworkId == networkId)
            .Include(c => c.MikroTikServer)
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (client is null)
        {
            return null;
        }

        client.Profile = await db.Profiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == client.ProfileId, ct);
        return client;
    }

    /// <summary>
    /// بعد تجديد ناجح: أعد تفعيل المشترك في التطبيق حتى لا تعيد مزامنة لاحقة تعطيل السرّ على MikroTik.
    /// </summary>
    public static void MarkClientActiveAfterRenewal(Client client)
    {
        // تاريخ الانتهاء يُخزَّن غالباً 00:00؛ الفصل الفعلي يكون عند وقت الشركة (مثلاً 23:59).
        // لا نمنع إعادة التفعيل لمجرد أن «اليوم = يوم الانتهاء».
        if (client.AccountExpirationDate is DateTime expiration
            && SubscriptionCutoff.ResolveDeadline(expiration, SubscriptionCutoff.DefaultMinutes) <= SubscriptionCutoff.Now())
        {
            return;
        }

        client.IsActive = true;
        client.ConnectionStatus = "مفعل";
    }
}
