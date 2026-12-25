namespace RadaTik.Domain.MikroTikProgramming;

public sealed record MikroTikWizardHint(string Key, string Title, string Body);

public static class MikroTikWizardHints
{
    private static readonly IReadOnlyDictionary<string, MikroTikWizardHint> Items =
        new Dictionary<string, MikroTikWizardHint>(StringComparer.OrdinalIgnoreCase)
        {
            ["board"] = new("board", "الموديل", "اختر جهاز MikroTik الحقيقي. المعالج يملأ عدد المنافذ ومنفذ الإنترنت تلقائياً."),
            ["routeros"] = new("routeros", "RouterOS", "انظر رقم الإصدار في Winbox أعلى النافذة. الإصدار 7 يستخدم أوامر واي فاي أحدث من الإصدار 6."),
            ["target"] = new("target", "نوع الجهاز", "جهاز جديد يعني راوتر فارغ تقريباً. جهاز قائم يعني أن عليه إعدادات سابقة، لذلك التوليد يكون حذراً ولا يمسح الموجود."),
            ["work"] = new("work", "وضع التوليد", "البناء الكامل يجهّز الراوتر من الصفر. الإضافة المحدودة تضيف الخدمة فقط إذا لم تكن موجودة."),
            ["identity"] = new("identity", "هوية الراوتر", "اسم يظهر داخل Winbox لتمييز الجهاز. لا يؤثر على سرعة المشتركين."),
            ["wan-port"] = new("wan-port", "منفذ الإنترنت", "هذا هو المنفذ الموصول بالمزوّد أو براوتر الإنترنت. لا تضع عليه خادم PPPoE أو Hotspot."),
            ["wan-mode"] = new("wan-mode", "طريقة أخذ الإنترنت", "DHCP إذا كان المزوّد يعطي العنوان تلقائياً. ثابت إذا أعطاك عنواناً محدداً. PPPoE إذا أعطاك اسم مستخدم وكلمة مرور للإنترنت."),
            ["wan-static"] = new("wan-static", "العنوان الثابت", "اكتب العنوان كما أعطاك المزوّد مع طول الشبكة، مثل 203.0.113.2/30، ثم بوابة المزوّد."),
            ["wan-pppoe"] = new("wan-pppoe", "حساب إنترنت المزوّد", "هذا حساب دخول الراوتر إلى الإنترنت، وليس حسابات المشتركين."),
            ["lan-ports"] = new("lan-ports", "منافذ المشتركين", "اختر المنافذ التي سيُربط عليها السويتش أو نقاط البث. لا تختر منفذ الإنترنت."),
            ["dns"] = new("dns", "DNS", "عناوين ترجمة أسماء المواقع. القيم الافتراضية مناسبة لمعظم الشركات."),
            ["mgmt"] = new("mgmt", "شبكة الإدارة", "الشبكة التي يُسمح منها بفتح Winbox. اجعلها تشمل شبكة المشتركين حتى لا يُقفل عليك الدخول بعد الاستيراد."),
            ["pppoe-speed"] = new("pppoe-speed", "فرض السرعة", "الأسهل ترك السرعة على بروفايل المشترك. الطابور البسيط وPCQ خيارات متقدمة لتوزيع السعة."),
            ["pppoe-profiles"] = new("pppoe-profiles", "باقات السرعة", "كل سطر باقة: الاسم ثم السرعة. مثال: 8M|8M/2M يعني تنزيل 8 ورفع 2. إذا وُجدت باقات الشركة تُستورد تلقائياً."),
            ["pppoe-one"] = new("pppoe-one", "جلسة واحدة", "يمنع دخول الحساب نفسه من جهازين في الوقت نفسه."),
            ["pppoe-server"] = new("pppoe-server", "واجهة خادم PPPoE", "الخادم يعمل على جسر المشتركين وليس على منفذ الإنترنت. اترك الاسم الافتراضي إن لم يكن لديك سبب لتغييره."),
            ["hotspot-gw"] = new("hotspot-gw", "بوابة Hotspot", "عنوان الراوتر داخل شبكة الضيوف. المشتركون يحصلون على عناوين من المدى المجاور."),
            ["hotspot-theme"] = new("hotspot-theme", "صفحة الدخول", "شكل صفحة تسجيل الدخول التي يراها الضيف. بعد التوليد نزّل login.html وارفعه إلى مجلد hotspot داخل الراوتر."),
            ["hotspot-rate"] = new("hotspot-rate", "سرعة Hotspot", "حد السرعة الافتراضي لمستخدم Hotspot، مثل 5M/5M."),
            ["radius"] = new("radius", "RADIUS", "خادم خارجي للتحقق من الحسابات. فعّله فقط إذا كان لديكم خادم RADIUS جاهز."),
            ["custom"] = new("custom", "المسار المخصص", "فعّل فقط الخدمات التي تريدها على هذا الراوتر. لا تجمع خدمتين على المنفذ نفسه."),
            ["generate"] = new("generate", "التوليد", "المنصة تنشئ ملفاً وتعليمات فقط. الاستيراد يتم يدوياً داخل MikroTik بعد أخذ نسخة احتياطية.")
        };

    public static IReadOnlyCollection<MikroTikWizardHint> All => Items.Values.ToList();

    public static MikroTikWizardHint Get(string key) =>
        Items.TryGetValue(key, out MikroTikWizardHint? hint)
            ? hint
            : new MikroTikWizardHint(key, "توضيح", "لا يوجد شرح إضافي لهذا الخيار.");
}
