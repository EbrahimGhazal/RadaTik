using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Models;

namespace RadaTik.Services.Profiles;

public sealed class ProfileSubscriberVisibilityService(ApplicationDbContext context)
    : ApplicationServiceBase(context), IProfileSubscriberVisibilityService
{
    public async Task<ProfileSubscriberVisibilityResult> ToggleAsync(
        int networkId,
        int profileId,
        CancellationToken ct = default)
    {
        Profile? profile = await Db.Profiles
            .FirstOrDefaultAsync(p => p.Id == profileId && p.NetworkId == networkId, ct);

        if (profile == null)
        {
            return ProfileSubscriberVisibilityResult.Fail("البروفايل المطلوب غير موجود ضمن الشبكة الحالية.");
        }

        bool visible = !profile.IsVisibleToSubscriber;
        profile.IsVisibleToSubscriber = visible;
        profile.UpdatedDate = DateTime.Now;
        await Db.SaveChangesAsync(ct);

        return ProfileSubscriberVisibilityResult.Ok(
            1,
            visible,
            BuildSingleMessage(profile.Name, visible));
    }

    public async Task<ProfileSubscriberVisibilityResult> SetVisibilityAsync(
        int networkId,
        IReadOnlyList<int> profileIds,
        bool visible,
        CancellationToken ct = default)
    {
        int[] ids = (profileIds ?? Array.Empty<int>())
            .Where(id => id > 0)
            .Distinct()
            .ToArray();

        if (ids.Length == 0)
        {
            return ProfileSubscriberVisibilityResult.Fail("لم يتم تحديد أي بروفايل.");
        }

        List<Profile> profiles = await Db.Profiles
            .Where(p => p.NetworkId == networkId && ids.Contains(p.Id))
            .ToListAsync(ct);

        if (profiles.Count == 0)
        {
            return ProfileSubscriberVisibilityResult.Fail("لا توجد بروفايلات مطابقة ضمن الشبكة الحالية.");
        }

        DateTime now = DateTime.Now;
        int updated = 0;
        foreach (Profile profile in profiles)
        {
            if (profile.IsVisibleToSubscriber == visible)
            {
                continue;
            }

            profile.IsVisibleToSubscriber = visible;
            profile.UpdatedDate = now;
            updated++;
        }

        if (updated > 0)
        {
            await Db.SaveChangesAsync(ct);
        }

        string action = visible ? "إظهار" : "إخفاء";
        string message = updated == 0
            ? $"كل البروفايلات المحددة {(visible ? "ظاهرة" : "مخفية")} للمشترك مسبقاً."
            : $"تم {action} {updated} بروفايل {(visible ? "للمشتركين" : "عن المشتركين")}.";

        return ProfileSubscriberVisibilityResult.Ok(updated, visible, message);
    }

    private static string BuildSingleMessage(string profileName, bool visible) =>
        visible
            ? $"تم إظهار السرعة «{profileName}» للمشتركين."
            : $"تم إخفاء السرعة «{profileName}» عن المشتركين. لن تظهر في بوابة المشترك وطلبات تغيير السرعة.";
}
