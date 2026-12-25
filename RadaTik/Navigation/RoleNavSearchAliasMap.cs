namespace RadaTik.Navigation;

/// <summary>
/// مرادفات بحث عربي/إنجليزي لمفاتيح روابط القائمة.
/// يسهّل إيجاد الصفحات حتى لو اختلفت تسمية التبويب عن ما يكتبه المستخدم.
/// </summary>
public static class RoleNavSearchAliasMap
{
    private static readonly Dictionary<string, string[]> ByKey =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["admin-mt-servers"] =
            [
                "مايكروتك", "ميكروتيك", "mikrotik", "راوتر", "سيرفر", "خوادم", "router"
            ],
            ["admin-mt-thresholds"] =
            [
                "مايكروتك", "ميكروتيك", "mikrotik", "عتبات", "تنبيه ترافك"
            ],
            ["admin-mt-traffic"] =
            [
                "مايكروتك", "ميكروتيك", "mikrotik", "ترافك", "traffic", "مراقبة"
            ],
            ["emp-mt-servers"] =
            [
                "مايكروتك", "ميكروتيك", "mikrotik", "راوتر", "سيرفر", "خوادم"
            ],
            ["emp-mt-thresholds"] =
            [
                "مايكروتك", "ميكروتيك", "mikrotik", "عتبات"
            ],
            ["emp-mt-traffic"] =
            [
                "مايكروتك", "ميكروتيك", "mikrotik", "ترافك", "traffic"
            ],
            ["admin-presence"] =
            [
                "واتساب", "whatsapp", "رابط واتساب", "صفحات التواصل", "فيسبوك", "سوشال",
                "رابط المشترك", "تواصل المشترك", "social"
            ],
            ["emp-presence"] =
            [
                "واتساب", "whatsapp", "رابط واتساب", "صفحات التواصل", "فيسبوك", "سوشال"
            ],
            ["admin-renewal-reminders"] =
            [
                "واتساب", "whatsapp", "تيليغرام", "telegram", "تذكير تجديد", "تجديد المشتركين",
                "api واتساب", "رسالة تذكير"
            ],
            ["emp-renewal-reminders"] =
            [
                "واتساب", "whatsapp", "تيليغرام", "telegram", "تذكير تجديد"
            ],
            ["admin-cs-settings"] =
            [
                "واتساب", "whatsapp", "قنوات", "ai", "فريق ai", "إعدادات ai", "قنوات واتساب"
            ],
            ["emp-cs-settings"] =
            [
                "واتساب", "whatsapp", "قنوات", "ai", "فريق ai", "إعدادات ai"
            ],
            ["admin-cs-mt-scripts"] =
            [
                "مايكروتك", "ميكروتيك", "mikrotik", "سكربت", "script"
            ],
            ["emp-cs-mt-scripts"] =
            [
                "مايكروتك", "ميكروتيك", "mikrotik", "سكربت", "script"
            ],
            ["admin-network"] =
            [
                "شبكة", "network", "إعدادات الشركة", "مدير الشركة"
            ],
            ["admin-clients"] =
            [
                "مشتركين", "عملاء", "clients", "subscribers"
            ],
            ["admin-add-client"] =
            [
                "إضافة مشترك", "مشترك جديد", "عميل جديد"
            ],

            // —— بوابة العميل ——
            ["cp-home"] = ["رئيسية", "لوحة", "home"],
            ["cp-renew"] = ["تجديد", "اشتراك", "renew", "دفع اشتراك"],
            ["cp-topup"] = ["رصيد", "تغذية", "محفظة", "topup"],
            ["cp-sham-cash"] = ["شام كاش", "دفع", "qr", "smart pay"],
            ["cp-maintenance"] = ["صيانة", "انترنت", "عطل", "لا يعمل", "wifi"],
            ["cp-support-chat"] = ["دعم", "محادثة", "شات", "chat"],
            ["cp-plans"] = ["باقة", "سرعة", "تغيير باقة", "plans"],
            ["cp-notifications"] = ["تنبيهات", "اشعارات"],
            ["cp-my-traffic"] = ["سرعة", "ترافك", "traffic"],
            ["cp-my-profile"] = ["بياناتي", "حسابي", "بروفايل", "profile"],

            // —— نقطة التحصيل ——
            ["cp-dashboard"] = ["تحصيل", "لوحة", "كاشير", "dashboard"],
            ["cp-history"] = ["سجل", "تاريخ", "عمليات", "history"],
            ["cp-wallet-topup"] = ["تغذية", "رصيد", "محفظة", "topup"],

            // —— مدير النظام ——
            ["sys-dashboard"] = ["لوحة", "dashboard", "رئيسية"],
            ["sys-join-requests"] = ["انضمام", "طلبات", "مديري شركات", "join"]
        };

    private static readonly (string TitleContains, string[] Aliases)[] ByTitleHint =
    [
        ("MikroTik", ["مايكروتك", "ميكروتيك", "mikrotik", "راوتر"]),
        ("مايكروتك", ["mikrotik", "ميكروتيك", "راوتر"]),
        ("صفحات التواصل", ["واتساب", "whatsapp", "فيسبوك", "رابط"]),
        ("تذكير تجديد", ["واتساب", "whatsapp", "تيليغرام", "telegram"]),
        ("إعدادات فريق AI", ["واتساب", "قنوات", "whatsapp", "ai"]),
        ("منشورات السوشال", ["واتساب", "سوشال", "فيسبوك"])
    ];

    public static IReadOnlyList<string> For(string? key, string title)
    {
        List<string> aliases = [];
        if (!string.IsNullOrWhiteSpace(key) && ByKey.TryGetValue(key, out string[]? byKey))
        {
            aliases.AddRange(byKey);
        }

        foreach ((string titleContains, string[] map) in ByTitleHint)
        {
            if (title.Contains(titleContains, StringComparison.OrdinalIgnoreCase))
            {
                aliases.AddRange(map);
            }
        }

        return aliases
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
