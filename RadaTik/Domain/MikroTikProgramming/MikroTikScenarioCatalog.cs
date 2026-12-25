namespace RadaTik.Domain.MikroTikProgramming;

public sealed record MikroTikScenarioDefinition(
    string Key,
    string Title,
    string Summary,
    string IconClass,
    bool Featured,
    IReadOnlyList<string> Highlights);

public static class MikroTikScenarioCatalog
{
    public static readonly IReadOnlyList<MikroTikScenarioDefinition> All =
    [
        new(
            MikroTikScenarioKeys.PppoeServer,
            "خادم PPPoE",
            "مجمّع وصول للمشتركين مع بروفايلات سرعة ومجمع عناوين وجدار حماية. بلا RADIUS.",
            "fas fa-network-wired",
            Featured: true,
            ["PPPoE server", "بروفايلات السرعة", "مجمع عناوين", "جلسة واحدة لكل حساب"]),
        new(
            MikroTikScenarioKeys.Hotspot,
            "خادم Hotspot",
            "بوابة دخول للضيوف أو الشبكة العامة مع شرائح سرعة وقالب صفحة دخول.",
            "fas fa-wifi",
            Featured: true,
            ["Hotspot", "DHCP", "شريحة سرعة", "صفحة دخول"]),
        new(
            MikroTikScenarioKeys.IspEdge,
            "حافة ISP",
            "PPPoE للمشتركين وHotspot على الجهاز نفسه مع فصل الواجهات.",
            "fas fa-broadcast-tower",
            Featured: true,
            ["PPPoE", "Hotspot", "NAT", "تقوية الإدارة"]),
        new(
            MikroTikScenarioKeys.BasicNat,
            "إنترنت أساسي + NAT",
            "وصلة WAN وجسر LAN وDHCP وخروج masquerade.",
            "fas fa-globe",
            Featured: false,
            ["WAN", "LAN", "DHCP", "NAT"]),
        new(
            MikroTikScenarioKeys.WifiRouter,
            "راوتر Wi-Fi",
            "شبكات لاسلكية متعددة، كل شبكة يمكن عزلها.",
            "fas fa-wifi",
            Featured: false,
            ["SSID", "عزل", "جسر LAN"]),
        new(
            MikroTikScenarioKeys.OfficeVlans,
            "مكتب مع VLAN",
            "جسر vlan-filtering وبوابة وDHCP لكل منطقة.",
            "fas fa-sitemap",
            Featured: false,
            ["VLAN", "SVI", "DHCP"]),
        new(
            MikroTikScenarioKeys.MultiPppoe,
            "PPPoE متعدد",
            "جلسات macvlan على واجهة أو أكثر لتوزيع الأحمال.",
            "fas fa-layer-group",
            Featured: false,
            ["macvlan", "PPPoE client"]),
        new(
            MikroTikScenarioKeys.CapsMan,
            "متحكّم CAPsMAN",
            "إدارة نقاط وصول متعددة من الراوتر المركزي.",
            "fas fa-tower-broadcast",
            Featured: false,
            ["CAPsMAN", "قنوات", "SSID"]),
        new(
            MikroTikScenarioKeys.Custom,
            "مخصص",
            "كل الخيارات ظاهرة: WAN وVLAN وPPPoE وHotspot وWi-Fi والطوابير والتقوية.",
            "fas fa-sliders",
            Featured: false,
            ["تحكم كامل"])
    ];

    public static MikroTikScenarioDefinition Get(string key) =>
        All.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))
        ?? All.First(s => s.Key == MikroTikScenarioKeys.Custom);
}
