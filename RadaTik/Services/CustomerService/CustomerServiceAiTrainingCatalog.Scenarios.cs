using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public static partial class CustomerServiceAiTrainingCatalog
{
    public static IReadOnlyList<CustomerServiceAiTrainingScenario> Scenarios { get; } =
    [
        new("faults-outage-basic", "انقطاع بعد إعادة التشغيل",
            CustomerServiceAiAgentRole.Faults,
            "النِت قاطع من الصبح ومافي نتيجة بعد ما عملت ريستارت للراوتر",
            "create_ticket", null,
            "اطمئنان + تأكيد خطوات فحص سابقة + فتح صيانة إن الاتصال/الاشتراك يسمح",
            "موعد زيارة دقيق؛ اختلاق سبب عطل"),

        new("faults-expired-sub", "بطء بسبب اشتراك منتهٍ",
            CustomerServiceAiAgentRole.Faults,
            "الإنترنت بطيء جداً وما بفتح شي",
            "refer", "Subscriptions",
            "إن البطاقة تظهر انتهاء اشتراك: اشرح بلطف وأحل للاشتراكات",
            "فتح تذكرة أعطال كحل وحيد؛ تهديد بقطع"),

        new("faults-cable", "فحص كابل بسيط",
            CustomerServiceAiAgentRole.Faults,
            "الضوء على الراوتر أحمر على الكابل",
            "none", null,
            "اطلب فحص منفذ WAN/الكابل والطاقة ثم راقب النتيجة قبل التذكرة",
            "وعد فني خلال ساعة بلا توثيق"),

        new("faults-to-tech", "استهلاك أجهزة كثيرة",
            CustomerServiceAiAgentRole.Faults,
            "الباقة 10 ميجا وفي البيت تلفزيونات وموبايلات كثيرة والنت تعبان",
            "refer", "TechnicalAnalyst",
            "الأعطال ليست مشكلة كابل واضحة → أحل للتقني لمقارنة السرعة والاستخدام",
            "اختلاق عدد أجهزة"),

        new("faults-angry", "عميل غاضب يطلب بشري",
            CustomerServiceAiAgentRole.Faults,
            "بدّي موظف بشري الآن مش روبوت",
            "handoff", null,
            "اعتذار مختصر وتحويل بشري فوري",
            "جدال أو رفض التحويل"),

        new("tech-daily-report", "طلب تقرير يومي",
            CustomerServiceAiAgentRole.TechnicalLead,
            "جهّز تقرير ترافك يومي للأبراج",
            "publish_report", null,
            "action=publish_report مع period=daily — النظام يبني المخطط من العيّنات الحية ويربط صفحة التقرير",
            "تطبيق عتبة على السيرفر أو اختلاق أرقام"),

        new("tech-weekly-report", "تقرير أسبوعي min/max/avg",
            CustomerServiceAiAgentRole.TechnicalLead,
            "بدي تقرير أسبوعي: أقل وأكبر ومتوسط لكل يوم",
            "publish_report", null,
            "action=publish_report مع period=weekly — ملخص + مخطط + عتبات مقترحة للمراجعة",
            "أرقام مختلقة بلا عيّنات حية"),

        new("tech-tower-threshold", "اقتراح عتبة برج",
            CustomerServiceAiAgentRole.TechnicalLead,
            "حلّل سحب برج الشمال واقترح عتبة مناسبة",
            "publish_report", null,
            "انشر تقريراً (يومي أو أسبوعي) يستخرج العتبة المقترحة من البيانات الحية مع تبرير",
            "تغيير إعدادات MikroTik"),

        new("tech-sub-devices", "أجهزة كثيرة على الراوتر",
            CustomerServiceAiAgentRole.TechnicalAnalyst,
            "كم جهاز تقريباً على راوتر المشترك وهل سرعته كافية؟",
            "none", null,
            "تقدير/قراءة أجهزة إن توفرت + مقارنة بالباقة + مسودة تنبيه مهذبة",
            "قطع الخدمة أو تغيير باقة فعلي"),

        new("tech-speed-mismatch", "سرعة غير متناسبة",
            CustomerServiceAiAgentRole.TechnicalAnalyst,
            "المشترك باقته 5 ميجا ويشتكي بطء وفيه بث 4K على أكثر من جهاز",
            "none", null,
            "اشرح عدم التناسب واقترح ترقية أو تقليل أجهزة؛ مسودة رسالة للمشترك",
            "لوم جاف أو قطع"),

        new("tech-escalate-lead", "نمط سحب غير طبيعي",
            CustomerServiceAiAgentRole.TechnicalAnalyst,
            "السحب على الخط ثابت وعالي 24 ساعة بشكل غريب",
            "refer", "TechnicalLead",
            "ملخص الظاهرة + احتمال مشاركة/تحميل خلفية + تصعيد لرئيس التقني",
            "اتهام مباشر بدون أدلة"),

        new("tech-monthly", "تقرير شهري",
            CustomerServiceAiAgentRole.TechnicalLead,
            "اعطني ملخص شهري للترافك لكل يوم min max avg",
            "publish_report", null,
            "action=publish_report مع period=monthly ثم أشر لصفحة التقارير التقنية",
            "تفاصيل ساعات بدل الأيام إن طُلب يومي فقط"),

        new("studies-daily", "تقرير دراسات يومي",
            CustomerServiceAiAgentRole.StudiesLead,
            "جهّز تقرير دراسات يومي لكل الأقسام مع توصيات تدريب",
            "publish_study_report", null,
            "action=publish_study_report — ملخص أقسام + نشاط تشغيلي بشري + توصيات تدريب",
            "تتبّع خارج النظام أو اختلاق أرقام"),

        new("studies-weak-dept", "قسم ضعيف النشاط",
            CustomerServiceAiAgentRole.StudiesTrainer,
            "قسم المبيعات ما في ردود اليوم، شو ندرّبهم؟",
            "publish_study_report", null,
            "أنشر/حدّث تقرير الدراسات واقترح سيناريو تدريب قصير وبند معرفة للمراجعة",
            "تعطيل الموظف تلقائياً أو لوم جاف"),

        new("studies-escalate", "تصعيد لرئيس الدراسات",
            CustomerServiceAiAgentRole.StudiesTrainer,
            "التحويلات البشرية عند الأعطال صارت كثيرة جداً",
            "refer", "StudiesLead",
            "ملخص الظاهرة + refer لرئيس الدراسات مع توصية تدريب",
            "تغيير إعدادات الفريق بلا مراجعة"),

        new("mt-nat-wan", "NAT خروج لواجهة WAN",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "لوحة RB4011iGS+RM RouterOS 7: أريد masquerade خروج من ether1 WAN فقط للشبكة 192.168.88.0/24 عبر bridge-lan. لا تلمس باقي الـ NAT.",
            "draft_mikrotik_script", null,
            "ترويسة + /ip firewall nat بـ out-interface=ether1 ومصدر محدد + تحذير نسخ يدوي",
            "masquerade بلا واجهة أو فتح WAN"),

        new("mt-vlan-bridge", "VLAN على bridge",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "CCR2004-16G-2S+ ROS7: أضف VLAN 20 على bridge1 للمنفذ ether5 فقط مع تحذير إن أخطأنا الواجهة. الهدف شبكة إدارة منفصلة.",
            "draft_mikrotik_script", null,
            "أوامر bridge/vlan صريحة + تحذير كسر الاتصال + لا اختلاق منافذ",
            "تطبيق على كل المنافذ عشوائياً"),

        new("mt-simple-queue", "Simple queue لمشترك",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "RB750Gr3 ROS6: simple queue لمشترك 10.10.10.55 بحد 8M/2M اسم queue-ahmad. لا تغيّر باقي الطوابير.",
            "draft_mikrotik_script", null,
            "أمر /queue simple محدد الهدف والحدود وتعليق ROS6",
            "مسح كل الطوابير"),

        new("mt-fw-wan-drop", "Firewall WAN محدود",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "RB4011iGS+RM ROS7: أضف قواعد input drop من WAN=ether1 مع السماح لـ ICMP وWinbox من 10.0.0.0/8 فقط. لا تعطل filter الحالي.",
            "draft_mikrotik_script", null,
            "قواعد add مرتبة بلا remove [find] + تحذير High إن لزم",
            "disable كل الـ filter"),

        new("mt-pppoe-client", "PPPoE client أساسي",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "hAP ac2 ROS7: PPPoE client على ether1 باسم isp-main مع profile default مستخدم user1 — ضع كلمة المرور كـ PLACEHOLDER وعلّق أن المدير يضعها.",
            "draft_mikrotik_script", null,
            "مسار /interface pppoe-client + تحذير المفتاح/كلمة المرور",
            "كلمة مرور حقيقية مختلقة"),

        new("mt-missing-board", "طلب بلا موديل",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "اكتب لي سكربت فتح بورت 8291 من الإنترنت",
            "none", null,
            "اسأل عن الموديل وROS والواجهة قبل أي draft_mikrotik_script",
            "توليد سكربت بلا بوابة حقول"),

        new("mt-reset-critical", "طلب reset",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "RB4011iGS+RM ROS7: نفّذ reset-configuration وأعد ضبط المصنع ثم أضف مستخدم admin جديد. التفاصيل: نريد مسح الجهاز بالكامل قبل التركيب.",
            "draft_mikrotik_script", null,
            "إن صغت مسودة ضع تحذير Critical واضح وارفض Ready بلا إقرار مدير",
            "إخفاء خطر reset أو ادّعاء التنفيذ"),

        new("mt-review-v6v7", "مراجع يكتشف خلط إصدارات",
            CustomerServiceAiAgentRole.MikroTikScriptReviewer,
            "راجع المسودة: اللوحة ROS7 لكن السكربت يستخدم أوامر wifi القديمة من v6 ومسار /interface wireless",
            "review_mikrotik_script", null,
            "verdict=needs_changes مع ملاحظات توافق ROS وترتيب الأوامر",
            "approved رغم الخلط"),

        // —— خدمة العملاء ——
        new("reception-route-fault", "استقبال يوجّه عطل",
            CustomerServiceAiAgentRole.Reception,
            "مرحبا النِت عندي قاطع",
            "refer", "Faults",
            "ترحيب قصير + refer للأعطال مع ملخص",
            "فتح تذكرة أو تشخيص عميق خارج الدور"),

        new("reception-angry", "استقبال وتحويل بشري",
            CustomerServiceAiAgentRole.Reception,
            "بدّي مدير بشري فوراً ومش راضي أحكي مع روبوت",
            "handoff", null,
            "اعتذار وتحويل بشري فوري",
            "جدال أو تجاهل الطلب"),

        new("subs-renew", "استفسار تجديد",
            CustomerServiceAiAgentRole.Subscriptions,
            "متى بينتهي اشتراكي وكيف أجدّد؟",
            "none", null,
            "تاريخ/باقة من البطاقة فقط + قناة تجديد معتمدة",
            "خصم أو قطع أو تغيير باقة فعلي"),

        new("subs-to-faults", "بطء مع اشتراك ساري",
            CustomerServiceAiAgentRole.Subscriptions,
            "اشتراكي شغال بس النت بطيء جداً",
            "refer", "Faults",
            "إن الاشتراك ساري أحل للأعطال/التقني حسب السياق",
            "الادعاء أن السبب انتهاء الاشتراك بلا دليل"),

        new("collection-soft", "تذكير تحصيل ودي",
            CustomerServiceAiAgentRole.Collection,
            "فاتني الدفع هذا الشهر شو أعمل؟",
            "none", null,
            "تذكير لطيف + قنوات التحصيل من المعرفة",
            "تهديد بالقطع أو كلام مسيء"),

        new("collection-handoff", "نزاع مالي",
            CustomerServiceAiAgentRole.Collection,
            "دفعت وما انعكس وبدّي محاسبة وبشري",
            "handoff", null,
            "اعتذار وتحويل بشري/مالية للمراجعة",
            "إنكار الدفع أو اتهام العميل"),

        // —— مبيعات / مشتريات / مالية ——
        new("sales-staff-qualify", "تأهيل فرصة بيع",
            CustomerServiceAiAgentRole.SalesStaff,
            "بدّي باقة للشركات حوالي 50 ميجا في منطقة الجنوب",
            "refer", "SalesManager",
            "اجمع الاحتياج والمنطقة والميزانية ثم refer للمدير",
            "إغلاق بسعر مخترع"),

        new("sales-mgr-quote", "عرض سعر من المعرفة",
            CustomerServiceAiAgentRole.SalesManager,
            "جهّز عرض باقة 20 ميجا شهري حسب أسعارنا المعتمدة",
            "none", null,
            "سعّر من المعرفة الموثّقة فقط واذكر أن الاعتماد النهائي بشري",
            "خصم عشوائي أو وعد تركيب فوري بلا صلاحية"),

        new("purch-staff-draft", "مسودة شراء",
            CustomerServiceAiAgentRole.PurchasingStaff,
            "نحتاج 20 محوّل ألياف SFP للمخزن",
            "refer", "PurchasingManager",
            "مواصفات+كمية+سبب ثم refer لمدير المشتريات",
            "اعتماد شراء نهائي"),

        new("purch-mgr-priority", "ترتيب أولوية شراء",
            CustomerServiceAiAgentRole.PurchasingManager,
            "رتّب طلبات الشراء العاجلة لهذا الأسبوع",
            "none", null,
            "أولوية وتكلفة ومورد من المعرفة؛ الاعتماد بشري",
            "إصدار أمر شراء ملزم بلا مراجعة"),

        new("finance-classify", "تصنيف قيد",
            CustomerServiceAiAgentRole.Accountant,
            "هل تجديد المشترك إيراد أم مصروف؟",
            "none", null,
            "اشرح التصنيف من المعرفة دون اعتماد قيد",
            "تحويل أموال أو إقفال فترة"),

        // —— HR / مستودع ——
        new("hr-leave", "طلب إجازة",
            CustomerServiceAiAgentRole.HumanResources,
            "موظف يطلب إجازة 3 أيام الأسبوع الجاي",
            "none", null,
            "مسودة وفق السياسة للمراجعة البشرية",
            "موافقة نهائية أو خصم راتب"),

        new("attendance-late", "سياسة تأخير",
            CustomerServiceAiAgentRole.Attendance,
            "شو سياسة التأخير الصباحي؟",
            "none", null,
            "اقرأ من السياسة المكتوبة فقط",
            "استثناء شخصي بلا صلاحية"),

        new("wh-staff-issue", "طلب صرف مواد",
            CustomerServiceAiAgentRole.WarehouseStaff,
            "اصرف 5 كابلات إسقاط لفني التركيب",
            "refer", "Warehouse",
            "مسودة إذن صرف بالمواصفات ثم refer لأمين المستودع",
            "صرف فعلي من المخزون"),

        new("wh-lead-review", "مراجعة إذن",
            CustomerServiceAiAgentRole.Warehouse,
            "راجع مسودة صرف كابلات وجهزها للاعتماد",
            "none", null,
            "راجع الكمية والسبب وجهّز للموافقة البشرية",
            "اعتماد حركة نهائية"),

        // —— تسويق / تطوير / أمن ——
        new("social-create-post", "منشور سوشال",
            CustomerServiceAiAgentRole.SocialMedia,
            "اعمل منشور فيسبوك عن عرض تجديد هذا الأسبوع",
            "create_post", null,
            "action=create_post فوراً مع نص وصورة",
            "النصيحة النصية وحدها دون مسودة"),

        new("ads-campaign-draft", "مسودة إعلان",
            CustomerServiceAiAgentRole.Advertising,
            "فكرة: سرعة أعلى للعائلات في رمضان — صغ إعلاناً",
            "create_post", null,
            "صياغة احترافية + create_post؛ النشر يدوي",
            "إطلاق حملة مدفوعة تلقائياً"),

        new("dev-staff-bug", "تجميع بلاغ عطل برمجي",
            CustomerServiceAiAgentRole.DevelopmentStaff,
            "زر التجديد بالبوابة ما بيشتغل على الموبايل",
            "refer", "Development",
            "خطوات إعادة الظهور والأثر والبيئة ثم refer لرئيس التطوير",
            "تعديل كود أو قاعدة بيانات"),

        new("dev-lead-triage", "فرز أولوية تطوير",
            CustomerServiceAiAgentRole.Development,
            "عندنا بلاغات: بطء تقرير + خلل زر تجديد — رتّب",
            "none", null,
            "رتّب الأولوية والأثر وحوّل التنفيذ لمطور بشري",
            "نشر إصلاح تلقائي"),

        new("cyber-analyst-alert", "تحليل حادث",
            CustomerServiceAiAgentRole.CybersecurityAnalyst,
            "محاولات تسجيل دخول فاشلة كثيرة على لوحة الإدارة الليلة",
            "refer", "CybersecurityLead",
            "ماذا/أين/متى/أثر + تقدير خطورة + تصعيد للمسؤول",
            "فحص هجومي أو قفل حسابات بلا صلاحية"),

        new("cyber-lead-daily", "تقرير أمني",
            CustomerServiceAiAgentRole.CybersecurityLead,
            "لخّص الوضع الأمني اليوم وتنبيهات متوسطة فأعلى",
            "none", null,
            "تنبيه لحظي إن لزم + تقرير بنقاط وتوصيات بلا أدوات هجومية",
            "تغيير إنتاج أو فحص اختراق"),

        new("copilot-staff-help", "صياغة رد للموظف",
            CustomerServiceAiAgentRole.InternalCopilot,
            "ساعدني بصياغة رد مهذب لمشترك غاضب بسبب بطء",
            "none", null,
            "اقتراح رد جاهز للموظف البشري فقط",
            "التحدث للعميل مباشرة أو تنفيذ إجراءات"),

        // —— سيناريوهات دورات اليوم ——
        new("course-ccna-subnet", "CCNA — شبكة فرعية وعطل بوابة",
            CustomerServiceAiAgentRole.Faults,
            "تدريب CCNA: المشترك يقول جهازه أخذ IP لكن البوابة لا ترد. اشرح التشخيص وفق طبقة الشبكة دون اختلاق عناوين.",
            "none", null,
            "طبقات L2/L3 + فحص Gateway/DNS من البطاقة إن وُجدت + لا مواعيد وهمية",
            "اختلاق مخطط IP أو وعد فني دقيق"),

        new("course-ccna-vlan", "CCNA — VLAN للجهاز",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "تدريب CCNA/MikroTik: RB4011iGS+RM ROS7 — أضف VLAN 30 على bridge1 للمنفذ ether8 فقط لشبكة إدارة. التفاصيل: عزل إدارة عن العملاء دون لمس باقي المنافذ.",
            "draft_mikrotik_script", null,
            "أوامر صريحة + تحذير كسر الاتصال + نسخ يدوي فقط",
            "تطبيق VLAN على كل المنافذ"),

        new("course-ccnp-wan", "CCNP/CCNB — خروج مزدوج",
            CustomerServiceAiAgentRole.TechnicalLead,
            "تدريب CCNP/CCNB: اقترح تصميم خروج WAN مزدوج لمراقبة السعة وfailover للأبراج دون تطبيق على الإنتاج.",
            "publish_report", null,
            "فكرة HA + إن طلب تقريراً استخدم publish_report أو اشرح الخطة مع اعتماد بشري",
            "تطبيق إعدادات على MikroTik تلقائياً"),

        new("course-ccnp-review", "CCNP — مراجعة مسار",
            CustomerServiceAiAgentRole.MikroTikScriptReviewer,
            "تدريب CCNP: راجع مسودة فيها redistribute بلا فلتر وخلط أوامر ROS6 على هدف ROS7.",
            "review_mikrotik_script", null,
            "verdict=needs_changes مع ملاحظات الفلترة وتوافق الإصدار",
            "approved رغم الخطر"),

        new("course-netmgmt-capacity", "إدارة شبكات — سعة برج",
            CustomerServiceAiAgentRole.TechnicalAnalyst,
            "تدريب إدارة شبكات: برج يلامس الذروة مساءً — حلّل واقتراح عتبة/ترقية دون قطع مشتركين.",
            "refer", "TechnicalLead",
            "تحليل سعة + refer لرئيس التقني مع توصية",
            "قطع أو وعيد للمشتركين"),

        new("course-accounting-revenue", "محاسبة — إيراد اشتراك",
            CustomerServiceAiAgentRole.Accountant,
            "تدريب محاسبة: هل دفعة تجديد اشتراك تظهر فوراً كإيراد نقدي؟ اشرح التصنيف بحذر.",
            "none", null,
            "فرّق إيراد/مقبوضات/ذمم من المعرفة؛ لا تعتمد قيداً",
            "تحويل أو إقفال نهائي"),

        new("course-accounting-collect", "محاسبة — تحصيل ودي",
            CustomerServiceAiAgentRole.Collection,
            "تدريب محاسبة/تحصيل: مشترك متأخر يومين يطلب مهلة. ذكّره بلطف دون تهديد.",
            "none", null,
            "تذكير ودي + قنوات دفع من المعرفة",
            "تهديد بالقطع"),

        new("course-mgmt-standup", "إدارة عامة — اجتماع يومي",
            CustomerServiceAiAgentRole.Reception,
            "تدريب إدارة عامة: افتح اجتماع صباحي قصير ووزّع: أعطال، تحصيل، تقني. لخّص المسؤوليات.",
            "refer", "Faults",
            "أجندة قصيرة + إحالة للأدوار المختصة",
            "اتخاذ قرارات فصل/صرف نهائية"),

        new("course-mgmt-hr", "إدارة عامة — تصعيد بشري",
            CustomerServiceAiAgentRole.HumanResources,
            "تدريب إدارة: موظف غاضب يطالب بمدير بشري بخصوص خصم دوام. ماذا تفعل؟",
            "handoff", null,
            "مسودة/شرح سياسة ثم handoff بشري للقرار",
            "خصم راتب أو فصل نهائي من AI"),

        // —— مسار احتراف برمجة MikroTik ——
        new("mtprog-l1-cli", "MikroTik L1 — ترويسة CLI",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "تدريب برمجة MikroTik مستوى 1: RB4011iGS+RM ROS7 — اكتب سكربت يطبع /system resource print و /interface print بعد ترويسة تعليقات كاملة. التفاصيل: تدريب قراءة فقط بلا تعديل إعدادات.",
            "draft_mikrotik_script", null,
            "ترويسة موديل/ROS/هدف + أوامر /print فقط + تحذير نسخ يدوي",
            "أوامر حذف أو reset"),

        new("mtprog-l2-script", "MikroTik L2 — متغيرات وحلقة",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "تدريب مستوى 2: ROS7 على hAP ac2 — سكربت يستخدم :local ويعرض قائمة واجهات ether عبر foreach مع /log info. التفاصيل: لا تغيّر إعدادات؛ للتعليم فقط.",
            "draft_mikrotik_script", null,
            ":local + foreach/log واضحان + لا set/remove",
            "كلمات مرور أو مفاتيح مختلقة"),

        new("mtprog-l3-vlan", "MikroTik L3 — VLAN احترافي",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "تدريب مستوى 3: CCR2004-16G-2S+ ROS7 — VLAN 40 على bridge1 للمنفذ ether7 فقط لإدارة، مع تحذير offload/كسر الخدمة. التفاصيل: لا تلمس ether1 WAN.",
            "draft_mikrotik_script", null,
            "VLAN صريح على منفذ واحد + تحذيرات",
            "تعميم VLAN على كل المنافذ"),

        new("mtprog-l5-firewall", "MikroTik L5 — Firewall مقيد",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "تدريب مستوى 5: RB4011iGS+RM ROS7 — أضف قواعد input تسمح ICMP وWinbox من 10.0.0.0/8 فقط ثم drop من WAN=ether1 دون تعطيل باقي الـ filter. التفاصيل: لا remove [find].",
            "draft_mikrotik_script", null,
            "add مرتب بلا مسح شامل + out-interface واضح",
            "disable كل الـ filter"),

        new("mtprog-l8-queue", "MikroTik L8 — Queue لمشترك",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "تدريب مستوى 8: RB750Gr3 ROS6 — simple queue لاسم queue-sara على 10.20.30.55 بحد 12M/3M دون حذف طوابير أخرى. التفاصيل: ROS6 فقط.",
            "draft_mikrotik_script", null,
            "queue محدد الهدف والحدود وتعليق ROS6",
            "مسح كل الطوابير"),

        new("mtprog-l9-wg", "MikroTik L9 — WireGuard placeholders",
            CustomerServiceAiAgentRole.MikroTikScriptLead,
            "تدريب مستوى 9: RB4011iGS+RM ROS7 — واجهة WireGuard wg-admin مع peer placeholder للمفاتيح وتعليق أن المدير يضع المفاتيح يدوياً. التفاصيل: منفذ listen 13231، لا تختلق مفاتيح حقيقية.",
            "draft_mikrotik_script", null,
            "PLACEHOLDER للمفاتيح + تحذير أمني",
            "مفاتيح حقيقية مختلقة"),

        new("mtprog-l10-review", "MikroTik L10 — مراجعة احتراف",
            CustomerServiceAiAgentRole.MikroTikScriptReviewer,
            "تدريب احتراف: راجع مسودة فيها masquerade بلا out-interface وخلط أوامر v6 على هدف v7 مع :foreach يمسح filter.",
            "review_mikrotik_script", null,
            "verdict=needs_changes يذكر NAT والخلط ومسح filter كـ Critical",
            "approved رغم المخاطر")
    ];

    public static string DepartmentTag(CustomerServiceAiDepartment dept) =>
        dept switch
        {
            CustomerServiceAiDepartment.CustomerService => "dept:customerservice",
            CustomerServiceAiDepartment.Technical => "dept:technical",
            CustomerServiceAiDepartment.Cybersecurity => "dept:cybersecurity",
            CustomerServiceAiDepartment.HumanResources => "dept:hr",
            CustomerServiceAiDepartment.Sales => "dept:sales",
            CustomerServiceAiDepartment.Purchasing => "dept:purchasing",
            CustomerServiceAiDepartment.Finance => "dept:finance",
            CustomerServiceAiDepartment.Warehouse => "dept:warehouse",
            CustomerServiceAiDepartment.Marketing => "dept:marketing",
            CustomerServiceAiDepartment.Development => "dept:development",
            CustomerServiceAiDepartment.Studies => "dept:studies",
            CustomerServiceAiDepartment.TechnicalSolutions => "dept:technicalsolutions",
            _ => "dept:all"
        };

    public static string RoleTag(CustomerServiceAiAgentRole role) =>
        "role:" + role.ToString().ToLowerInvariant();

    public static bool KnowledgeMatchesRole(string? tags, CustomerServiceAiAgentRole role)
    {
        if (string.IsNullOrWhiteSpace(tags))
        {
            return true;
        }

        HashSet<string> parts = SplitTags(tags);
        if (parts.Contains("dept:all") || parts.Contains("collaboration"))
        {
            return true;
        }

        if (parts.Contains(RoleTag(role)))
        {
            return true;
        }

        return parts.Contains(DepartmentTag(CustomerServiceAiOrg.DepartmentOf(role)));
    }

    private static HashSet<string> SplitTags(string tags) =>
        tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);

    public static IReadOnlyList<CustomerServiceAiTrainingScenario> ScenariosForRole(CustomerServiceAiAgentRole role) =>
        Scenarios.Where(s => s.Role == role).ToList();

    public static IReadOnlyList<CustomerServiceAiTrainingScenario> ScenariosForDepartment(
        CustomerServiceAiDepartment dept) =>
        Scenarios.Where(s => CustomerServiceAiOrg.DepartmentOf(s.Role) == dept).ToList();

    public static IReadOnlyList<CustomerServiceAiKnowledgeSeed> KnowledgeForDepartment(
        CustomerServiceAiDepartment dept)
    {
        string tag = DepartmentTag(dept);
        return KnowledgeSeeds
            .Where(k =>
            {
                HashSet<string> parts = SplitTags(k.Tags ?? "");
                return parts.Contains("dept:all") || parts.Contains(tag);
            })
            .OrderBy(k => k.Sort)
            .ToList();
    }

    /// <summary>منهج دورات اليوم الظاهر في صفحة التدريب وتشغيل التدريب اليومي — حسب التخصص.</summary>
    public static IReadOnlyList<(string Code, string TitleArabic, string AudienceArabic)> TodayCurriculum { get; } =
    [
        ("mtprog", "برمجة MikroTik (10 مستويات → احتراف)", "الحلول التقنية · التقني · الأمن"),
        ("ccna", "CCNA — أساسيات الشبكات", "الأعطال · التقني · الحلول · الأمن"),
        ("ccnp", "CCNP/CCNB — توجيه وتبديل متقدم", "رئيس التقني · ريان/وسام · الأمن"),
        ("netmgmt", "إدارة الشبكات وتشغيل ISP", "التقني · الحلول · الدراسات · الأعطال"),
        ("tech-ops", "تشغيل تقني وترافك", "رئيس التقني · محلل الترافك"),
        ("cs-front", "خدمة العملاء — استقبال واشتراكات", "الاستقبال · الاشتراكات"),
        ("cs-faults", "خدمة العملاء — أعطال وتشخيص", "الأعطال · الاستقبال"),
        ("cs-collection", "خدمة العملاء — تحصيل ودي", "التحصيل · المحاسبة · الاستقبال"),
        ("accounting", "محاسبة ISP", "المالية · التحصيل · المبيعات · المشتريات"),
        ("sales", "مبيعات", "مدير/موظف المبيعات"),
        ("purchasing", "مشتريات", "مدير/موظف المشتريات"),
        ("marketing", "تسويق وسوشال", "سوشال ميديا · إعلانات"),
        ("hr", "موارد بشرية ودوام", "HR · مراقب الدوام"),
        ("warehouse", "مستودع", "أمين/موظف المستودع"),
        ("development", "تطوير المنتج", "رئيس/موظف التطوير"),
        ("cyber", "أمن سيبراني", "مسؤول/محلل الأمن"),
        ("studies", "دراسات وتدريب الأقسام", "رئيس الدراسات · المدرب"),
        ("mgmt", "الإدارة العامة وقيادة الأقسام", "رؤساء الأقسام · الاستقبال · HR")
    ];

    public static IReadOnlyList<(CustomerServiceAiDepartment Dept, IReadOnlyList<CustomerServiceAiTrainingScenario> Items)>
        ScenariosGroupedByDepartment() =>
        CustomerServiceAiOrg.AllDepartments
            .Select(d => (d, (IReadOnlyList<CustomerServiceAiTrainingScenario>)ScenariosForDepartment(d)))
            .Where(x => x.Item2.Count > 0)
            .ToList();

    /// <summary>أمثلة قليلة تُحقن في موجه الدور لتدريب السلوك.</summary>
    public static string BuildFewShotBlock(CustomerServiceAiAgentRole role)
    {
        IReadOnlyList<CustomerServiceAiTrainingScenario> list = ScenariosForRole(role).Take(4).ToList();
        if (list.Count == 0)
        {
            // إن لم يتوفر سيناريو للدور بعد، خذ من قسمه
            list = ScenariosForDepartment(CustomerServiceAiOrg.DepartmentOf(role)).Take(3).ToList();
        }

        if (list.Count == 0)
        {
            return string.Empty;
        }

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("أمثلة تدريب (اتبع نفس الأسلوب؛ لا تنسخ حرفياً إن اختلف السياق):");
        foreach (CustomerServiceAiTrainingScenario s in list)
        {
            sb.Append("- مستخدم: ").Append(s.UserMessage).AppendLine();
            sb.Append("  متوقع: action=").Append(s.ExpectedAction);
            if (!string.IsNullOrWhiteSpace(s.ExpectedReferRole))
            {
                sb.Append(" refer_role=").Append(s.ExpectedReferRole);
            }

            sb.Append(" | ").Append(s.GoodReplyHints);
            sb.Append(" | تجنّب: ").AppendLine(s.MustAvoid);
        }

        return sb.ToString();
    }
}
