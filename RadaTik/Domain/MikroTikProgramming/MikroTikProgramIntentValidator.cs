using System.Net;
using System.Text.RegularExpressions;

namespace RadaTik.Domain.MikroTikProgramming;

public sealed class MikroTikProgramValidationResult
{
    public bool IsValid => Errors.Count == 0;
    public List<string> Errors { get; } = [];
    public List<string> Warnings { get; } = [];
}

public static class MikroTikProgramIntentValidator
{
    private static readonly Regex IdentityName = new("^[A-Za-z0-9._-]{1,32}$", RegexOptions.Compiled);
    private static readonly Regex RateLimit = new(@"^\d+[KMG]?/\d+[KMG]?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DnsName = new(@"^[A-Za-z0-9]([A-Za-z0-9.-]{0,61}[A-Za-z0-9])?$", RegexOptions.Compiled);

    public static MikroTikProgramValidationResult Validate(MikroTikProgramIntent intent)
    {
        var result = new MikroTikProgramValidationResult();
        if (!MikroTikScenarioKeys.IsKnown(intent.ScenarioKey))
        {
            result.Errors.Add("السيناريو غير معروف.");
        }

        if (intent.RouterOsMajor is not (6 or 7))
        {
            result.Errors.Add("إصدار RouterOS يجب أن يكون 6 أو 7.");
        }

        if (string.IsNullOrWhiteSpace(intent.BoardModel) || intent.BoardModel.Trim().Length < 3)
        {
            result.Errors.Add("حدّد موديل اللوحة.");
        }

        if (intent.Wans.Count == 0)
        {
            result.Errors.Add("أضف وصلة WAN واحدة على الأقل.");
        }

        MikroTikInterfaceInventory inventory = MikroTikBoardCatalog.BuildInventory(
            intent.BoardKey, intent.EtherCount, intent.SfpCount, intent.SfpPlusCount,
            intent.WifiCount, intent.WifiPackage, intent.RouterOsMajor);

        HashSet<string> known = inventory.All.ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> wanIfaces = new(StringComparer.OrdinalIgnoreCase);

        foreach (WanLinkIntent wan in intent.Wans)
        {
            if (string.IsNullOrWhiteSpace(wan.Interface) || !known.Contains(wan.Interface))
            {
                result.Errors.Add($"واجهة WAN غير موجودة على هذا الموديل: {wan.Interface}");
            }
            else if (!wanIfaces.Add(wan.Interface))
            {
                result.Errors.Add($"واجهة WAN مكررة: {wan.Interface}");
            }

            if (wan.Mode == WanAddressingMode.Static)
            {
                if (!IsCidr(wan.AddressCidr))
                {
                    result.Errors.Add($"عنوان WAN الثابت غير صالح على {wan.Interface}.");
                }

                if (!IsIpv4(wan.Gateway))
                {
                    result.Errors.Add($"بوابة WAN غير صالحة على {wan.Interface}.");
                }
            }

            if (wan.Mode == WanAddressingMode.PppoeClient && string.IsNullOrWhiteSpace(wan.PppoeUser))
            {
                result.Errors.Add($"أدخل اسم مستخدم PPPoE لوصلة {wan.Name}.");
            }
        }

        foreach (string port in intent.LanPorts)
        {
            if (!known.Contains(port))
            {
                result.Errors.Add($"منفذ المشتركين غير موجود على هذا الموديل: {port}");
            }
            else if (wanIfaces.Contains(port))
            {
                result.Errors.Add($"المنفذ {port} مستخدم كـ WAN ولا يجوز وضعه في جسر LAN.");
            }
        }

        bool needsPppoe = intent.ScenarioKey is MikroTikScenarioKeys.PppoeServer or MikroTikScenarioKeys.IspEdge
            || (intent.ScenarioKey == MikroTikScenarioKeys.Custom && intent.EnablePppoe);
        bool needsHotspot = intent.ScenarioKey is MikroTikScenarioKeys.Hotspot or MikroTikScenarioKeys.IspEdge
            || (intent.ScenarioKey == MikroTikScenarioKeys.Custom && intent.EnableHotspot);

        if (needsPppoe)
        {
            ValidatePppoe(intent, result, wanIfaces);
        }

        if (needsHotspot)
        {
            ValidateHotspot(intent, result, wanIfaces);
        }

        if (needsPppoe && needsHotspot
            && string.Equals(intent.Pppoe.ServerInterface, intent.Hotspot.Interface, StringComparison.OrdinalIgnoreCase)
            && intent.ScenarioKey == MikroTikScenarioKeys.IspEdge)
        {
            result.Warnings.Add("حافة ISP تعمل بأمان أعلى إذا فُصل Hotspot عن جسر مشتركي PPPoE.");
        }

        if (intent.EnableRadius || intent.Pppoe.UseRadius || intent.Hotspot.UseRadius)
        {
            if (!IsIpv4(intent.Radius.Address))
            {
                result.Errors.Add("عنوان خادم RADIUS غير صالح.");
            }
        }

        if (intent.TargetMode == MikroTikProgramTargetMode.Existing
            && intent.WorkMode == MikroTikProgramWorkMode.FullBuild)
        {
            result.Warnings.Add("الجهاز القائم: البناء الكامل قد يقطع المشتركين. نفّذ داخل MikroTik بعد نسخة export، ويفضّل وضع الإضافة.");
        }

        if (intent.WorkMode == MikroTikProgramWorkMode.Additive)
        {
            result.Warnings.Add("وضع الإضافة يتجنب المسح العام، لكنه لا يغني عن مراجعة السكربت قبل الاستيراد.");
        }

        return result;
    }

    public static bool IsCidr(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string[] parts = value.Split('/');
        return parts.Length == 2
            && IsIpv4(parts[0])
            && int.TryParse(parts[1], out int prefix)
            && prefix is >= 0 and <= 32;
    }

    public static bool IsIpv4(string? value) =>
        !string.IsNullOrWhiteSpace(value) && IPAddress.TryParse(value, out IPAddress? ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;

    public static bool IsSafeName(string? value) =>
        !string.IsNullOrWhiteSpace(value) && IdentityName.IsMatch(value.Trim());

    public static bool IsRateLimit(string? value) =>
        !string.IsNullOrWhiteSpace(value) && RateLimit.IsMatch(value.Trim());

    private static void ValidatePppoe(MikroTikProgramIntent intent, MikroTikProgramValidationResult result, HashSet<string> wanIfaces)
    {
        PppoeIntent pppoe = intent.Pppoe;
        if (!IsSafeName(pppoe.ServiceName) || !IsSafeName(pppoe.PoolName))
        {
            result.Errors.Add("اسم خدمة PPPoE أو اسم المجمع غير صالح. استخدم حروفاً وأرقاماً وشرطة فقط.");
        }

        if (!IsIpv4(pppoe.LocalAddress) || !IsCidr(pppoe.SubscriberCidr) || !IsPoolRange(pppoe.PoolRange))
        {
            result.Errors.Add("عناوين PPPoE أو مدى المجمع غير صالح.");
        }

        if (!IsSafeName(pppoe.ServerInterface))
        {
            result.Errors.Add("واجهة خادم PPPoE غير صالحة.");
        }
        else if (wanIfaces.Contains(pppoe.ServerInterface))
        {
            result.Errors.Add("خادم PPPoE يجب أن يعمل على واجهة المشتركين وليس على WAN.");
        }

        if (pppoe.Profiles.Count == 0)
        {
            result.Errors.Add("أضف بروفايل سرعة واحداً على الأقل لخادم PPPoE.");
        }

        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (SpeedProfileIntent profile in pppoe.Profiles)
        {
            if (!IsSafeName(profile.Name))
            {
                result.Errors.Add($"اسم بروفايل PPPoE غير صالح: {profile.Name}");
            }
            else if (!names.Add(profile.Name))
            {
                result.Errors.Add($"بروفايل PPPoE مكرر: {profile.Name}");
            }

            if (!IsRateLimit(profile.RateLimit))
            {
                result.Errors.Add($"حد السرعة غير صالح للبروفايل {profile.Name}. المثال: 10M/3M");
            }
        }
    }

    private static void ValidateHotspot(MikroTikProgramIntent intent, MikroTikProgramValidationResult result, HashSet<string> wanIfaces)
    {
        HotspotIntent hotspot = intent.Hotspot;
        if (!IsSafeName(hotspot.ServerName) || !IsSafeName(hotspot.PoolName) || !IsSafeName(hotspot.UserProfile))
        {
            result.Errors.Add("أسماء Hotspot غير صالحة.");
        }

        if (!IsCidr(hotspot.GatewayCidr) || !IsPoolRange(hotspot.PoolRange))
        {
            result.Errors.Add("عنوان بوابة Hotspot أو مدى المجمع غير صالح.");
        }

        if (!IsRateLimit(hotspot.RateLimit))
        {
            result.Errors.Add("حد سرعة Hotspot غير صالح. المثال: 5M/5M");
        }

        if (!IsSafeName(hotspot.Interface))
        {
            result.Errors.Add("واجهة Hotspot غير صالحة.");
        }
        else if (wanIfaces.Contains(hotspot.Interface))
        {
            result.Errors.Add("خادم Hotspot يجب ألا يعمل على واجهة WAN.");
        }

        if (string.IsNullOrWhiteSpace(hotspot.DnsName) || !DnsName.IsMatch(hotspot.DnsName.Trim()))
        {
            result.Errors.Add("أدخل اسم DNS صالحاً لبوابة Hotspot.");
        }
    }

    private static bool IsPoolRange(string? range)
    {
        if (string.IsNullOrWhiteSpace(range))
        {
            return false;
        }

        string[] parts = range.Split('-', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && IsIpv4(parts[0]) && IsIpv4(parts[1]);
    }
}
