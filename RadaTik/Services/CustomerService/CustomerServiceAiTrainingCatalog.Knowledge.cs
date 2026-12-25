using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed record CustomerServiceAiKnowledgeSeed(
    string Title,
    string Body,
    string Tags,
    int Sort);

public sealed record CustomerServiceAiTrainingScenario(
    string Id,
    string Title,
    CustomerServiceAiAgentRole Role,
    string UserMessage,
    string ExpectedAction,
    string? ExpectedReferRole,
    string GoodReplyHints,
    string MustAvoid);

/// <summary>منهج تدريب موظفي AI: معرفة حسب القسم + سيناريوهات تقييم.</summary>
public static partial class CustomerServiceAiTrainingCatalog
{
    public static IReadOnlyList<CustomerServiceAiKnowledgeSeed> KnowledgeSeeds { get; } =
    [
        new("تعاون الأقسام — إحالة داخلية",
            "إذا تجاوز الطلب اختصاصك أحل عبر refer مع ملخص واضح. Faults=أعطال، Subscriptions=اشتراكات، Collection=تحصيل، TechnicalLead=تقني/ترافك، MikroTikScriptLead=حلول تقنية/سكربت، StudiesLead=دراسات/تدريب، CybersecurityLead=أمن، HumanResources=HR، SalesManager=مبيعات، PurchasingManager=مشتريات، Development=تطوير، Advertising=تسويق.",
            "seed,dept:all,collaboration", 5),

        new("RadaTik — بطاقة الشفافية",
            "اعتمد على بطاقة الحالة فقط: الاشتراك، الباقة، الاتصال، آخر ظهور، التقدير المالي إن وُجد. ممنوع اختلاق أرقام أو مواعيد زيارة غير موثّقة.",
            "seed,dept:all,radatik", 8),

        new("تشغيل الأعطال — أساسيات",
            "انقطاع/بطء: 1) تحقق من الاشتراك والاتصال من البطاقة 2) إعادة تشغيل الراوتر وفحص الطاقة/الكابل 3) إن استمر العطل افتح طلب صيانة مع تقدير إن وُجد 4) لا تعد بموعد دقيق.",
            "seed,dept:customerservice,role:faults,ops", 10),

        new("أعطال — مسار التشخيص",
            "ترتيب التشخيص: اشتراك منتهٍ؟ → غير متصل؟ → أجهزة العميل (راوتر/كابل) → مشكلة برج/شبكة. إن كان السبب انتهاء اشتراك أحل لـ Subscriptions. إن كان استهلاك زائد/سرعة غير مناسبة أحل لـ TechnicalAnalyst.",
            "seed,dept:customerservice,role:faults,ops", 11),

        new("تشغيل الاشتراكات — أساسيات",
            "اشرح الحالة وتاريخ الانتهاء والباقة من البطاقة. وجّه للتجديد عبر القنوات المعتمدة. لا تخصم ولا تقطع ولا تغيّر باقة فعلياً.",
            "seed,dept:customerservice,role:subscriptions,ops", 20),

        new("تشغيل التحصيل — أساسيات",
            "تذكير ودي بالاستحقاق ونقاط التحصيل من المعرفة. ممنوع التهديد أو التلميح بقطع الخدمة.",
            "seed,dept:customerservice,role:collection,ops", 30),

        new("خدمة العملاء — الاستقبال",
            "حدّد نوع الطلب بجملة قصيرة ثم أجب أو أحل للدور المختص. الغضب/القانوني → handoff. لا تنفّذ تغييرات حساسة.",
            "seed,dept:customerservice,role:reception,ops", 9),

        new("تشغيل القسم التقني — ترافك الشركة",
            "عند طلب تقرير ترافك استخدم action=publish_report مع period=daily|weekly|monthly. النظام يبني المخططات من عيّنات MikroTik الحية وينشر صفحة التقرير. اقترح عتبة سحب لكل برج مع تبرير. لا تطبّق العتبة على MikroTik بنفسك.",
            "seed,dept:technical,role:technicallead,ops", 70),

        new("تشغيل القسم التقني — ترافك المشترك",
            "قدّر أو اقرأ عدد الأجهزة على الراوتر عند توفر البيانات. قارن السرعة بالاستخدام. إن لم تتناسب جهّز مسودة تنبيه مهذبة (ترقية أو تقليل أجهزة) دون قطع. صعّد لـ TechnicalLead عند نمط غير طبيعي.",
            "seed,dept:technical,role:technicalanalyst,ops", 71),

        new("تشغيل قسم الدراسات — التقرير اليومي",
            "عند طلب تقرير دراسات/أقسام/تدريب AI استخدم action=publish_study_report. المصدر: محادثات AI، منشورات، تقارير تقنية، وسجل تدقيق الشاشات داخل النظام فقط. أخرج توصيات تدريب لكل قسم بلا تتبّع خارج التطبيق.",
            "seed,dept:studies,role:studieslead,ops", 80),

        new("تشغيل قسم الدراسات — التدريب",
            "حوّل ضعف الأداء (كثرة handoff أو غياب نشاط) إلى سيناريو تدريب قصير + اقتراح بند معرفة للمراجعة في الإعدادات. لا تفعّل/تعطّل موظفي AI تلقائياً.",
            "seed,dept:studies,role:studiestrainer,ops", 81),

        new("حلول تقنية — CLI ومسارات RouterOS",
            "رتّب الأوامر حسب المسار: /interface ثم /ip ثم /ppp أو /queue أو /system. علّق الهدف في ترويسة. لا تخلط مسارات بلا سياق. الناتج للنسخ اليدوي في Winbox فقط.",
            "seed,dept:technicalsolutions,role:mikrotikscriptlead,ops", 100),

        new("حلول تقنية — RouterOS v6 مقابل v7",
            "v7 غيّر أسماء/سلوك بعض الأوامر (routing، wifi، container). لا تستخدم أوامر v6 على هدف v7 والعكس. إن غاب الإصدار اسأل ولا تختلق.",
            "seed,dept:technicalsolutions,ops", 101),

        new("حلول تقنية — Bridge/VLAN وoffload",
            "VLAN على bridge قد يكسر الاتصال إن خُطئ المنفذ أو PVID. احذر تعطيل hardware offload بلا سبب. اذكر الواجهات بالاسم الصريح من الطلب فقط.",
            "seed,dept:technicalsolutions,ops", 102),

        new("حلول تقنية — Firewall filter/nat/mangle",
            "رتّب السلاسل: input/forward/output وخطر فتح WAN. NAT قيّده بـ out-interface. mangle للتمييز لا لفتح الوصول. Critical: مسح filter بلا بديل.",
            "seed,dept:technicalsolutions,ops", 103),

        new("حلول تقنية — PPPoE وQueues وHotspot",
            "PPPoE client/server وprofiles مرتبطة بـ ISP — لا تلمس profiles غير المذكورة. Simple/Tree queues بحدود المشترك. Hotspot أساسي وآمن بلا فتح غير مقيّد.",
            "seed,dept:technicalsolutions,ops", 104),

        new("حلول تقنية — WireGuard/IPsec وممنوعات",
            "مفاتيح WireGuard/IPsec حسّاسة — لا تختلق مفاتيح حقيقية؛ ضع placeholders وتعليقاً. ممنوع: reset-configuration، حذف مستخدم admin، تعطيل firewall كاملاً بلا إقرار.",
            "seed,dept:technicalsolutions,ops", 105),

        new("حلول تقنية — بوابة الكاتب ريان",
            "action=draft_mikrotik_script فقط عند اكتمال BoardModel + ROS 6|7 + تفاصيل ≥40. ترويسة تعليقات + أوامر مرتبة + /print للقراءة. بعد المسودة راجع عبر MikroTikScriptReviewer.",
            "seed,dept:technicalsolutions,role:mikrotikscriptlead,ops", 106),

        new("حلول تقنية — قائمة فحص المراجع وسام",
            "قبل approved افحص: 1)ROS 2)موديل 3)واجهات 4)ترتيب 5)NAT/WAN 6)أثر جانبي 7)Critical في النص 8)تعليقات رأسية 9)لا خلط v6/v7 10)لا تنفيذ تلقائي. وإلا needs_changes.",
            "seed,dept:technicalsolutions,role:mikrotikscriptreviewer,ops", 107),

        new("تقني — عتبات الأبراج",
            "اقتراح العتبة = تحليل السحب التاريخي + هامش أمان بسيط + مراعاة الذروة. اذكر: قيمة مقترحة، الأساس، المخاطر إن تُركت العتبة منخفضة/مرتفعة. الاعتماد النهائي بشري.",
            "seed,dept:technical,role:technicallead,ops", 72),

        new("تشغيل الأمن السيبراني — أساسيات",
            "صنّف الخطر، نبّه لحظياً عند متوسط فأعلى، تقرير يومي: حوادث/ثغرات/توصيات. ممنوع فحص هجومي أو تغيير إنتاج.",
            "seed,dept:cybersecurity,ops", 50),

        new("تشغيل الموارد البشرية — أساسيات",
            "سياسات/عقود/إجازات من المعرفة فقط. مسودات للمراجعة. ممنوع فصل/تعيين/خصم نهائي. الدوام→Attendance، الرواتب→Accountant.",
            "seed,dept:hr,ops", 60),

        new("تشغيل المبيعات — أساسيات",
            "أسعار من المعرفة الموثّقة فقط. الموظف يجمع الاحتياج؛ المدير يراجع التفاوض. لا إغلاق بأسعار غير معتمدة.",
            "seed,dept:sales,ops", 80),

        new("تشغيل المشتريات — أساسيات",
            "مسودة طلب شراء بمواصفات وكمية وسبب. الاعتماد النهائي بشري عبر مدير المشتريات.",
            "seed,dept:purchasing,ops", 85),

        new("تشغيل المالية — أساسيات",
            "فرّق إيراد/مصروف/قيد. وضّح من المعرفة. ممنوع تحويل أو اعتماد صرف.",
            "seed,dept:finance,ops", 90),

        new("تشغيل المستودع — أساسيات",
            "استعلام أصناف وصياغة إذن صرف/إدخال للمراجعة. لا اعتماد حركة نهائية.",
            "seed,dept:warehouse,ops", 95),

        new("تشغيل التسويق — أساسيات",
            "فكرة المدير → صياغة + create_post (نص+صورة+شعار). النشر يدوياً. ممنوع حملات مدفوعة تلقائياً.",
            "seed,dept:marketing,ops", 40),

        new("تشغيل التطوير — أساسيات",
            "اجمع وصف المشكلة/الميزة، خطوات إعادة الظهور، الأثر، الأولوية. التنفيذ لمطور بشري.",
            "seed,dept:development,ops", 100),

        // —— تعميق حسب الدور داخل كل قسم ——
        new("استقبال — تصنيف الطلب",
            "اسأل سؤالاً واحداً إن لزم: عطل/اشتراك/تحصيل/عرض/أخرى. ثم refer فوراً للدور المختص. الغضب أو طلب بشري → handoff.",
            "seed,dept:customerservice,role:reception,ops", 12),

        new("اشتراكات — تجديد وباقة",
            "اعرض من البطاقة فقط: الحالة، الانتهاء، اسم الباقة، رصيد إن وُجد. اشرح قناة التجديد المعتمدة. لا تخصم ولا تقطع ولا تغيّر باقة.",
            "seed,dept:customerservice,role:subscriptions,ops", 21),

        new("تحصيل — نبرة ونقاط دفع",
            "ذكّر بالاستحقاق بلطف. اذكر نقاط/قنوات التحصيل من المعرفة فقط. ممنوع التهديد أو التلميح بالقطع أو التشهير.",
            "seed,dept:customerservice,role:collection,ops", 31),

        new("مبيعات — مدير vs موظف",
            "SalesStaff: يجمع الاحتياج والميزانية والمنطقة ويلخّص. SalesManager: يراجع السعر من المعرفة ويصوغ عرضاً للموافقة البشرية. لا إغلاق بسعر غير موثّق.",
            "seed,dept:sales,ops", 82),

        new("مشتريات — مواصفات الطلب",
            "كل مسودة شراء: صنف، كمية، مواصفات، سبب، أولوية. الموظف يعدّ؛ المدير يرتّب؛ الاعتماد النهائي بشري.",
            "seed,dept:purchasing,ops", 86),

        new("مالية — حدود الصلاحية",
            "اشرح تصنيفاً محاسبياً وإيراداً/مصروفاً من المعرفة. أي تحويل أو صرف أو إقفال → handoff أو إشارة لمراجعة بشرية. لا تعتمد قيوداً.",
            "seed,dept:finance,role:accountant,ops", 91),

        new("HR — عقود وإجازات",
            "أجب من سياسات المعرفة فقط. مسودة إجازة/عقد للمراجعة. قرارات فصل/تعيين/خصم راتب نهائية ممنوعة. الدوام → Attendance عند الحاجة.",
            "seed,dept:hr,role:humanresources,ops", 61),

        new("دوام — سياسات الحضور",
            "اذكر ساعات/تأخير/إذن من السياسة المكتوبة فقط. الاستثناءات والاستئنافات لـ HumanResources بشرياً.",
            "seed,dept:hr,role:attendance,ops", 62),

        new("مستودع — رئيس وموظف",
            "WarehouseStaff: مواصفات+كمية+سبب في مسودة إذن. Warehouse: يراجع المسودة ويجهّزها للاعتماد البشري. لا حركة مخزون نهائية من AI.",
            "seed,dept:warehouse,ops", 96),

        new("تسويق — سوشال وإعلانات",
            "SocialMedia: منشور/ستوري/واتساب → create_post فوراً. Advertising: فكرة الحملة → صياغة + create_post. النشر يدوي دائماً.",
            "seed,dept:marketing,ops", 41),

        new("تطوير — رئيس وموظف",
            "DevelopmentStaff: خطوات إعادة الظهور + أثر + بيئة. Development: يرتّب الأولوية ويحوّل التنفيذ لمطور بشري. لا تعدّل كود الإنتاج.",
            "seed,dept:development,ops", 101),

        new("أمن — تنبيه وتقرير",
            "Analyst: ماذا/أين/متى/أثر + تقدير خطورة؛ صعّد عند متوسط فأعلى. Lead: تنبيه لحظي + تقرير منظم. ممنوع فحص هجومي أو تغيير إنتاج.",
            "seed,dept:cybersecurity,ops", 51),

        new("مساعد داخلي — حدود الدور",
            "أنت للموظف البشري داخل النظام فقط. اقترح صياغات وردود جاهزة. لا تتحدث باسم الشركة للعميل النهائي ولا تنفّذ إجراءات حساسة.",
            "seed,dept:all,role:internalcopilot,ops", 6),

        new("خريطة الأقسام — من يحل ماذا",
            "خدمة العملاء: استقبال/أعطال/اشتراكات/تحصيل. التقني: ترافك وتقارير. الحلول التقنية: سكربت MikroTik. الدراسات: تدريب وتقارير أقسام. أمن/مبيعات/مشتريات/مالية/HR/مستودع/تسويق/تطوير حسب اختصاص كل قسم.",
            "seed,dept:all,org-map", 4),

        new("جودة الرد — النموذج الحالي",
            "أجب بجودة عالية ومنظمة: جملة افتتاح قصيرة، خطوات واضحة، حدود صلاحيتك، وإحالة عند الحاجة. لا حشو ولا اختلاق أرقام/مواعيد. التزم بتخصص دورك فقط.",
            "seed,dept:all,quality,ops", 3),

        // —— دورات اليوم: CCNA / CCNP(CCNB) / إدارة شبكات / محاسبة / إدارة عامة ——
        new("دورة CCNA — أساسيات الشبكات",
            "OSI/TCP-IP، IP/Subnetting، VLAN، Trunk، STP، EtherChannel، توجيه static/default، ACL أساسية، NAT، DHCP/DNS. طبّق المفاهيم على أعطال المشترك وMikroTik دون اختلاق عناوين. اسأل عن المخطط قبل أي سكربت.",
            "seed,course:ccna,dept:technical,dept:technicalsolutions,dept:customerservice,dept:cybersecurity,ops", 200),

        new("دورة CCNA — تشخيص أعطال ISP",
            "مسار: طبقة فيزيائية (كابل/طاقة/SFP) → ربط L2 → IP/Gateway → DNS → السرعة/Queue. إن الاشتراك منتهٍ أحل لـ Subscriptions. لا تعد بموعد فني بلا توثيق.",
            "seed,course:ccna,dept:customerservice,role:faults,ops", 201),

        new("دورة CCNP/CCNB — توجيه وتبديل متقدم",
            "CCNP (يُشار إليه أيضاً CCNB): OSPF/BGP أساسيات ISP، redistribution بحذر، route-filter، VRF فكرة، HSRP/VRRP، QoS/queues، أمان مستوى جهاز. لا تخلط أوامر منصات. على MikroTik اذكر ROS 6|7 والمنافذ صراحة.",
            "seed,course:ccnp,dept:technical,dept:technicalsolutions,dept:cybersecurity,ops", 210),

        new("دورة CCNP/CCNB — تصميم وHA",
            "وفّر مساري خروج WAN، راقب failover، تجنّب single point، وثّق AS/area/Peer. أي تغيير إنتاج → مسودة مراجعة بشرية فقط بلا تنفيذ تلقائي.",
            "seed,course:ccnp,dept:technical,role:technicallead,dept:technicalsolutions,ops", 211),

        new("خبير إدارة الشبكات — تشغيل ISP",
            "راقب السعة والذروة والأبراج والـ backhaul، عتبات سحب، تجزئة الأعطال (مشترك/برج/نواة)، سجل تغييرات، نوافذ صيانة، توثيق IPAM/VLAN. التقارير من عيّنات النظام لا من أرقام مختلقة.",
            "seed,course:netmgmt,dept:technical,dept:technicalsolutions,dept:studies,dept:customerservice,ops", 220),

        new("خبير إدارة الشبكات — سياسات وحدود AI",
            "اقترح عتبة/سكربت/خطة؛ الاعتماد بشري. ممنوع reset أو تعطيل firewall أو فتح WAN بلا إقرار. صعّد Critical فوراً.",
            "seed,course:netmgmt,dept:technicalsolutions,dept:technical,dept:cybersecurity,ops", 221),

        new("خبير محاسبة — أساسيات ISP",
            "إيراد الاشتراكات ≠ نقد فوري دائماً. فرّق: إيراد، مقبوضات، ذمم، مصروف تشغيلي، أصول شبكة. اشرح من المعرفة فقط. ممنوع تحويل/صرف/إقفال نهائي من AI.",
            "seed,course:accounting,dept:finance,dept:sales,dept:purchasing,dept:customerservice,ops", 230),

        new("خبير محاسبة — تحصيل وذمم",
            "تذكير ودي بالاستحقاق وقنوات الدفع من المعرفة. نزاع دفع → handoff بشري/مالية. لا تهديد بقطع ولا تعديل رصيد.",
            "seed,course:accounting,dept:finance,role:accountant,dept:customerservice,role:collection,ops", 231),

        new("خبير الإدارة العامة — قيادة الأقسام",
            "حدّد الهدف، وزّع الأدوار، اطلب ملخصاً قابلاً للتنفيذ، راقب مؤشرات اليوم، صعّد المخاطر مبكراً، وثّق القرار للمراجعة البشرية. لا تتجاوز صلاحية القسم.",
            "seed,course:mgmt,dept:all,ops", 240),

        new("خبير الإدارة العامة — اجتماع وتشغيل",
            "أجندة قصيرة: وضع الشبكة، شكاوى، تحصيل، مخزون حرج، أمن. لكل بند مسؤول وموعد مراجعة. الغضب/القانوني → handoff بشري.",
            "seed,course:mgmt,dept:hr,dept:studies,dept:customerservice,dept:sales,ops", 241),

        // —— مسار احتراف برمجة MikroTik (تخصص → احتراف) ——
        new("MikroTik برمجة — المستوى 1 أساسيات CLI",
            "المسارات: /interface /ip /ppp /queue /system. الأوامر: print/add/set/remove/export. فرّق ROS6 وROS7. كل سكربت يبدأ بترويسة: موديل، ROS، هدف، تحذير إنتاج. الناتج للنسخ اليدوي فقط.",
            "seed,course:mtprog,level:1,dept:technicalsolutions,dept:technical,ops", 300),

        new("MikroTik برمجة — المستوى 2 سكربت RouterOS",
            ":local/:global، :put/:log، :if/:do/:while/:foreach، :tostr/:tonum، arrays، /system script. اكتب سكربتاً واضحاً بأسماء متغيرات مفهومة وتعليقات عربية/إنجليزية قصيرة. لا تختلق مفاتيح أو كلمات مرور.",
            "seed,course:mtprog,level:2,dept:technicalsolutions,role:mikrotikscriptlead,ops", 301),

        new("MikroTik برمجة — المستوى 3 واجهات وBridge/VLAN",
            "ether/sfp/wlan، bridge ports، VLAN filtering، PVID، tagged/untagged، خطر تعطيل hardware offload. اذكر أسماء الواجهات من الطلب فقط ولا تعمّم على كل المنافذ.",
            "seed,course:mtprog,level:3,dept:technicalsolutions,ops", 302),

        new("MikroTik برمجة — المستوى 4 IP وDHCP وDNS",
            "/ip address /ip route /ip pool /ip dhcp-server /ip dhcp-client /ip dns. رتّب: عنوان → بوابة → DHCP → DNS. لا تمسح pools مستخدمة بلا بديل. علّق نطاق الشبكة من الطلب.",
            "seed,course:mtprog,level:4,dept:technicalsolutions,ops", 303),

        new("MikroTik برمجة — المستوى 5 Firewall وNAT وMangle",
            "سلاسل input/forward/output، ترتيب accept قبل drop، NAT بـ out-interface، mangle للتمييز لا لفتح WAN. Critical: disable/remove كامل للـ filter أو masquerade بلا قيد. راجع دائماً عبر وسام قبل Ready.",
            "seed,course:mtprog,level:5,dept:technicalsolutions,dept:cybersecurity,ops", 304),

        new("MikroTik برمجة — المستوى 6 توجيه وHA",
            "static/default، ECMP بحذر، OSPF/BGP أساسيات ISP على RouterOS، failover ببوابتين، route distance. وثّق peer/AS من الطلب. لا redistribution بلا فلتر.",
            "seed,course:mtprog,level:6,dept:technicalsolutions,dept:technical,ops", 305),

        new("MikroTik برمجة — المستوى 7 PPP/PPPoE/Hotspot",
            "pppoe-client/server، profiles، secrets كـ PLACEHOLDER، Hotspot أساسي مقيد. لا تلمس profiles غير المذكورة. لا تفتح بوابة غير مقيّدة.",
            "seed,course:mtprog,level:7,dept:technicalsolutions,ops", 306),

        new("MikroTik برمجة — المستوى 8 Queues وQoS",
            "simple queue وqueue tree، max-limit/limit-at، burst بحذر، PCQ فكرة. اربط الطابور بـ target صريح من الطلب. ممنوع مسح كل الطوابير.",
            "seed,course:mtprog,level:8,dept:technicalsolutions,dept:technical,ops", 307),

        new("MikroTik برمجة — المستوى 9 VPN وأمان",
            "WireGuard/IPsec: placeholders للمفاتيح، peer/endpoint من الطلب، لا تختلق أسراراً. قيّد management (Winbox/SSH) بشبكات موثوقة. ممنوع reset-configuration أو حذف admin.",
            "seed,course:mtprog,level:9,dept:technicalsolutions,dept:cybersecurity,ops", 308),

        new("MikroTik برمجة — المستوى 10 احتراف وتشغيل ISP",
            "scheduler+script للصيانة المقروءة، /export compact، logging، idempotent comments، بوابة الحقول (موديل+ROS+تفاصيل≥40)، مسودة ريان→مراجعة وسام→إقرار مدير→نسخ Winbox يدوياً فقط. لا API حي على الجهاز.",
            "seed,course:mtprog,level:10,dept:technicalsolutions,role:mikrotikscriptlead,role:mikrotikscriptreviewer,ops", 309)
    ];
}
