using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

/// <summary>توجيه نيّة رخيص بدون LLM — كلمات مفتاحية عربية.</summary>
public static class CustomerServiceIntentRouter
{
    public static CustomerServiceIntentCategory Detect(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return CustomerServiceIntentCategory.General;
        }

        string normalized = Normalize(text);

        if (ContainsAny(normalized, "تحويل", "موظف بشري", "بشري", "handoff", "انسان", "إنسان"))
        {
            return CustomerServiceIntentCategory.Handoff;
        }

        if (ContainsAny(normalized, "محاسب", "محاسبه", "محاسبة", "قيد محاسبي", "ميزانيه", "ميزانية",
                "فاتوره شركه", "فاتورة شركة", "صرفيات", "ايراد", "إيراد", "تكلفه تشغيل"))
        {
            return CustomerServiceIntentCategory.Accounting;
        }

        if (ContainsAny(normalized, "مراقب دوام", "دوام", "حضور", "انصراف", "بصمه", "بصمة",
                "تاخير دوام", "تأخر دوام", "اجازه موظف", "إجازة موظف", "وردیه", "وردية"))
        {
            return CustomerServiceIntentCategory.Attendance;
        }

        if (ContainsAny(normalized, "مستودع", "مخزن", "مخزون", "امين مستودع", "أمين مستودع",
                "صرف مواد", "ادخال مواد", "إدخال مواد", "جرد", "راوترات بالمخزن"))
        {
            return CustomerServiceIntentCategory.Warehouse;
        }

        if (ContainsAny(normalized, "مدير مبيعات", "موظف مبيعات", "مبيعات", "عرض سعر", "عقد جديد",
                "عميل محتمل", "تسعير باقه", "تسعير باقة", "بيع اشتراك"))
        {
            return CustomerServiceIntentCategory.Sales;
        }

        if (ContainsAny(normalized, "مدير مشتريات", "موظف مشتريات", "مشتريات", "طلب شراء",
                "مورد", "توريد", "فاتوره شراء", "فاتورة شراء", "امر شراء"))
        {
            return CustomerServiceIntentCategory.Purchasing;
        }

        if (ContainsAny(normalized, "سوشال", "سوشيال", "منصات", "فيسبوك", "انستغرام", "انستقرام",
                "تيكتوك", "تيك توك", "تعليق صفحه", "تعليق صفحة", "منشور"))
        {
            return CustomerServiceIntentCategory.SocialMedia;
        }

        if (ContainsAny(normalized, "اعلان", "إعلان", "اعلانات", "إعلانات", "حمله اعلانيه",
                "حملة إعلانية", "بوست ممول", "تارجت", "استهداف", "ads", "اعلان ممول"))
        {
            return CustomerServiceIntentCategory.Advertising;
        }

        if (ContainsAny(normalized, "تطوير", "برمجه", "برمجة", "باگ", "باج", "bug", "feature",
                "تكامل", "api", "نظام راداتيك", "تحديث النظام", "مطور"))
        {
            return CustomerServiceIntentCategory.Development;
        }

        if (ContainsAny(normalized, "امن سيبراني", "أمن سيبراني", "سيبراني", "هجمات", "هجوم",
                "ثغره", "ثغرة", "ثغرات", "اختراق", "فيروس", "malware", "ransomware",
                "phishing", "تصيد", "جدار ناري", "firewall", "ddos", "دي دوس",
                "تقرير امني", "تقرير أمني", "خطر امني", "خطر أمني", "cyber"))
        {
            return CustomerServiceIntentCategory.Cybersecurity;
        }

        if (ContainsAny(normalized, "موارد بشريه", "موارد بشرية", "hr", "توظيف", "تعيين",
                "فصل موظف", "استقاله", "استقالة", "عقد عمل", "رواتب موظفين",
                "تقييم اداء", "تقييم أداء", "شكوى موظف", "تدريب موظفين",
                "لوائح داخليه", "لوائح داخلية", "سياسة موارد"))
        {
            return CustomerServiceIntentCategory.HumanResources;
        }

        if (ContainsAny(normalized, "سكربت", "سكريبت", "script", "routeros", "routerboard",
                "winbox", "terminal mikrotik", "مايكروتيك سكربت", "حلول تقنية",
                "firewall", "mangle", "hotspot", "pppoe", "wireguard", "queue tree",
                "simple queue", "bridge vlan", "nat masquerade"))
        {
            return CustomerServiceIntentCategory.MikroTikScript;
        }

        if (ContainsAny(normalized, "دراسات", "تدريب موظفي ai", "تدريب فريق ai", "مدرب ai",
                "تقرير دراسات", "تقرير الاقسام", "تقرير الأقسام", "تحليل اداء الاقسام",
                "تحليل أداء الأقسام", "توصيات تدريب", "study report", "studies"))
        {
            return CustomerServiceIntentCategory.Studies;
        }

        if (ContainsAny(normalized, "ترافك", "ترافيك", "traffic", "قسم تقني", "التقني",
                "عتبه برج", "عتبة برج", "عتبات الابراج", "عتبات الأبراج",
                "اجهزه متصله", "أجهزة متصلة", "عدد الاجهزه", "عدد الأجهزة",
                "سرعه غير مناسبه", "سرعة غير مناسبة", "تقرير ترافك", "تقرير ترافيك",
                "سحب بيانات", "استهلاك برج", "مراقبه ترافك", "مراقبة ترافك"))
        {
            return CustomerServiceIntentCategory.Technical;
        }

        if (ContainsAny(normalized, "تحصيل", "نقطه تحصيل", "نقطة تحصيل", "ادفع عند", "مكتب التحصيل", "فاتوره متاخره", "فاتورة متأخرة"))
        {
            return CustomerServiceIntentCategory.Collection;
        }

        if (ContainsAny(normalized, "شو صار", "شو وضع", "حالة الطلب", "متابعة الطلب", "وضع الطلب", "رقم الطلب", "طلبي"))
        {
            return CustomerServiceIntentCategory.RequestStatus;
        }

        if (ContainsAny(normalized, "تغيير سرعه", "تغيير سرعة", "تغيير باقه", "تغيير باقة", "ترقية", "باقة اسرع", "باقة أسرع"))
        {
            return CustomerServiceIntentCategory.SpeedChange;
        }

        if (ContainsAny(normalized, "طلب صيانه", "طلب صيانة", "افتح طلب", "زيارة فني", "صيانه", "صيانة"))
        {
            return CustomerServiceIntentCategory.CreateTicket;
        }

        if (ContainsAny(normalized, "تجديد", "منتهي", "انتهاء", "صلاحية", "اشتراك", "فاتورة", "دفع", "رصيد"))
        {
            return CustomerServiceIntentCategory.Renewal;
        }

        if (ContainsAny(normalized, "بطء", "بطيء", "ثقل", "ضعيف"))
        {
            return CustomerServiceIntentCategory.Slow;
        }

        if (ContainsAny(normalized, "انقطاع", "ما في نت", "مافي نت", "لا يوجد انترنت", "لا يوجد إنترنت",
                "نت قاطع", "غير متصل", "قاطع", "ما بيفتح", "ما بشتغل", "عطل"))
        {
            return CustomerServiceIntentCategory.Outage;
        }

        return CustomerServiceIntentCategory.General;
    }

    public static CustomerServiceAiAgentRole RoleFor(CustomerServiceIntentCategory intent) =>
        intent switch
        {
            CustomerServiceIntentCategory.Outage
                or CustomerServiceIntentCategory.Slow
                or CustomerServiceIntentCategory.CreateTicket => CustomerServiceAiAgentRole.Faults,
            CustomerServiceIntentCategory.Renewal
                or CustomerServiceIntentCategory.SpeedChange => CustomerServiceAiAgentRole.Subscriptions,
            CustomerServiceIntentCategory.Collection => CustomerServiceAiAgentRole.Collection,
            CustomerServiceIntentCategory.Accounting => CustomerServiceAiAgentRole.Accountant,
            CustomerServiceIntentCategory.Attendance => CustomerServiceAiAgentRole.Attendance,
            CustomerServiceIntentCategory.Warehouse => CustomerServiceAiAgentRole.Warehouse,
            CustomerServiceIntentCategory.Sales => CustomerServiceAiAgentRole.SalesManager,
            CustomerServiceIntentCategory.Purchasing => CustomerServiceAiAgentRole.PurchasingManager,
            CustomerServiceIntentCategory.SocialMedia => CustomerServiceAiAgentRole.SocialMedia,
            CustomerServiceIntentCategory.Advertising => CustomerServiceAiAgentRole.Advertising,
            CustomerServiceIntentCategory.Development => CustomerServiceAiAgentRole.Development,
            CustomerServiceIntentCategory.Cybersecurity => CustomerServiceAiAgentRole.CybersecurityLead,
            CustomerServiceIntentCategory.HumanResources => CustomerServiceAiAgentRole.HumanResources,
            CustomerServiceIntentCategory.Technical => CustomerServiceAiAgentRole.TechnicalLead,
            CustomerServiceIntentCategory.Studies => CustomerServiceAiAgentRole.StudiesLead,
            CustomerServiceIntentCategory.MikroTikScript => CustomerServiceAiAgentRole.MikroTikScriptLead,
            CustomerServiceIntentCategory.Handoff => CustomerServiceAiAgentRole.Reception,
            _ => CustomerServiceAiAgentRole.Reception
        };

    /// <summary>ترتيب بدائل الدور عند تعطيل المفضّل.</summary>
    public static IReadOnlyList<CustomerServiceAiAgentRole> RoleCascade(CustomerServiceIntentCategory intent)
    {
        CustomerServiceAiAgentRole preferred = RoleFor(intent);
        return preferred switch
        {
            CustomerServiceAiAgentRole.SalesManager =>
                [CustomerServiceAiAgentRole.SalesManager, CustomerServiceAiAgentRole.SalesStaff, CustomerServiceAiAgentRole.Reception],
            CustomerServiceAiAgentRole.PurchasingManager =>
                [CustomerServiceAiAgentRole.PurchasingManager, CustomerServiceAiAgentRole.PurchasingStaff, CustomerServiceAiAgentRole.Reception],
            CustomerServiceAiAgentRole.CybersecurityLead =>
                [CustomerServiceAiAgentRole.CybersecurityLead, CustomerServiceAiAgentRole.CybersecurityAnalyst, CustomerServiceAiAgentRole.Reception],
            CustomerServiceAiAgentRole.TechnicalLead =>
                [CustomerServiceAiAgentRole.TechnicalLead, CustomerServiceAiAgentRole.TechnicalAnalyst, CustomerServiceAiAgentRole.Faults, CustomerServiceAiAgentRole.Reception],
            CustomerServiceAiAgentRole.StudiesLead =>
                [CustomerServiceAiAgentRole.StudiesLead, CustomerServiceAiAgentRole.StudiesTrainer, CustomerServiceAiAgentRole.Reception],
            CustomerServiceAiAgentRole.MikroTikScriptLead =>
                [CustomerServiceAiAgentRole.MikroTikScriptLead, CustomerServiceAiAgentRole.MikroTikScriptReviewer, CustomerServiceAiAgentRole.TechnicalLead, CustomerServiceAiAgentRole.Reception],
            CustomerServiceAiAgentRole.Warehouse =>
                [CustomerServiceAiAgentRole.Warehouse, CustomerServiceAiAgentRole.WarehouseStaff, CustomerServiceAiAgentRole.Reception],
            CustomerServiceAiAgentRole.Development =>
                [CustomerServiceAiAgentRole.Development, CustomerServiceAiAgentRole.DevelopmentStaff, CustomerServiceAiAgentRole.Reception],
            CustomerServiceAiAgentRole.Reception => [CustomerServiceAiAgentRole.Reception],
            _ => [preferred, CustomerServiceAiAgentRole.Reception]
        };
    }

    public static CustomerServicePriority PriorityFor(CustomerServiceIntentCategory intent) =>
        intent switch
        {
            CustomerServiceIntentCategory.Handoff => CustomerServicePriority.Urgent,
            CustomerServiceIntentCategory.Cybersecurity => CustomerServicePriority.Urgent,
            CustomerServiceIntentCategory.Outage
                or CustomerServiceIntentCategory.CreateTicket => CustomerServicePriority.Elevated,
            CustomerServiceIntentCategory.Development
                or CustomerServiceIntentCategory.Accounting
                or CustomerServiceIntentCategory.HumanResources
                or CustomerServiceIntentCategory.Technical
                or CustomerServiceIntentCategory.Studies
                or CustomerServiceIntentCategory.MikroTikScript => CustomerServicePriority.Elevated,
            _ => CustomerServicePriority.Normal
        };

    public static string RoleLabelArabic(CustomerServiceAiAgentRole role) =>
        role switch
        {
            CustomerServiceAiAgentRole.Reception => "رئيس خدمة العملاء",
            CustomerServiceAiAgentRole.Faults => "فني أعطال",
            CustomerServiceAiAgentRole.Subscriptions => "موظف اشتراكات",
            CustomerServiceAiAgentRole.Collection => "موظف تحصيل",
            CustomerServiceAiAgentRole.InternalCopilot => "مساعد داخلي",
            CustomerServiceAiAgentRole.Accountant => "رئيس المالية",
            CustomerServiceAiAgentRole.Attendance => "مراقب دوام",
            CustomerServiceAiAgentRole.Warehouse => "رئيس المستودع",
            CustomerServiceAiAgentRole.WarehouseStaff => "موظف مستودع",
            CustomerServiceAiAgentRole.SalesManager => "مدير المبيعات",
            CustomerServiceAiAgentRole.SalesStaff => "موظف مبيعات",
            CustomerServiceAiAgentRole.PurchasingManager => "مدير المشتريات",
            CustomerServiceAiAgentRole.PurchasingStaff => "موظف مشتريات",
            CustomerServiceAiAgentRole.SocialMedia => "موظف سوشال",
            CustomerServiceAiAgentRole.Advertising => "مدير التسويق",
            CustomerServiceAiAgentRole.Development => "رئيس التطوير",
            CustomerServiceAiAgentRole.DevelopmentStaff => "موظف تطوير",
            CustomerServiceAiAgentRole.CybersecurityLead => "رئيس الأمن السيبراني",
            CustomerServiceAiAgentRole.CybersecurityAnalyst => "محلل أمن سيبراني",
            CustomerServiceAiAgentRole.HumanResources => "مدير الموارد البشرية",
            CustomerServiceAiAgentRole.TechnicalLead => "رئيس القسم التقني",
            CustomerServiceAiAgentRole.TechnicalAnalyst => "محلل ترافك",
            CustomerServiceAiAgentRole.StudiesLead => "رئيس قسم الدراسات",
            CustomerServiceAiAgentRole.StudiesTrainer => "مدرب دراسات",
            CustomerServiceAiAgentRole.MikroTikScriptLead => "رئيس الحلول التقنية",
            CustomerServiceAiAgentRole.MikroTikScriptReviewer => "مراجع سكربت MikroTik",
            _ => role.ToString()
        };

    public static string IntentLabelArabic(CustomerServiceIntentCategory intent) =>
        intent switch
        {
            CustomerServiceIntentCategory.Outage => "انقطاع",
            CustomerServiceIntentCategory.Renewal => "تجديد/اشتراك",
            CustomerServiceIntentCategory.Slow => "بطء",
            CustomerServiceIntentCategory.CreateTicket => "طلب صيانة",
            CustomerServiceIntentCategory.SpeedChange => "تغيير سرعة",
            CustomerServiceIntentCategory.RequestStatus => "متابعة طلب",
            CustomerServiceIntentCategory.Handoff => "طلب موظف",
            CustomerServiceIntentCategory.Collection => "تحصيل",
            CustomerServiceIntentCategory.Accounting => "محاسبة",
            CustomerServiceIntentCategory.Attendance => "دوام",
            CustomerServiceIntentCategory.Warehouse => "مستودع",
            CustomerServiceIntentCategory.Sales => "مبيعات",
            CustomerServiceIntentCategory.Purchasing => "مشتريات",
            CustomerServiceIntentCategory.SocialMedia => "سوشال ميديا",
            CustomerServiceIntentCategory.Advertising => "إعلانات",
            CustomerServiceIntentCategory.Development => "تطوير",
            CustomerServiceIntentCategory.Cybersecurity => "أمن سيبراني",
            CustomerServiceIntentCategory.HumanResources => "موارد بشرية",
            CustomerServiceIntentCategory.Technical => "ترافك تقني",
            CustomerServiceIntentCategory.Studies => "دراسات وتدريب",
            CustomerServiceIntentCategory.MikroTikScript => "سكربت MikroTik",
            _ => "عام"
        };

    /// <summary>شرح مختصر لعمل الدور — للعرض في واجهة الإعدادات وتوجيه الـ AI.</summary>
    public static string RoleExplanationArabic(CustomerServiceAiAgentRole role) =>
        role switch
        {
            CustomerServiceAiAgentRole.Reception =>
                "رئيس قسم خدمة العملاء: يستقبل الاستفسارات، يوزّع العمل على فني الأعطال/الاشتراكات/التحصيل، ويجيب أو يحوّل دون تغييرات حساسة.",
            CustomerServiceAiAgentRole.Faults =>
                "فني أعطال تابع لخدمة العملاء: يشخّص الانقطاع والبطء، يقترح خطوات سريعة، ويفتح طلب صيانة عند الحاجة دون مواعيد وهمية.",
            CustomerServiceAiAgentRole.Subscriptions =>
                "موظف اشتراكات: يشرح حالة الاشتراك والانتهاء والترقية من البطاقة فقط، ويوجّه للتجديد دون خصم أو قطع.",
            CustomerServiceAiAgentRole.Collection =>
                "موظف تحصيل: يذكّر بالاستحقاق ويوجّه لنقاط التحصيل من معرفة الشركة، بلا تهديد أو قطع خدمة.",
            CustomerServiceAiAgentRole.InternalCopilot =>
                "مساعد داخلي للموظف البشري فقط: يقترح ردّاً جاهزاً للمراجعة، ولا يخاطب العميل كموظف ظاهر.",
            CustomerServiceAiAgentRole.Accountant =>
                "رئيس قسم المالية: يوضّح القيود والإيرادات والمصروفات من المعرفة المعتمدة، دون تنفيذ تحويلات أو اعتماد صرفيات.",
            CustomerServiceAiAgentRole.Attendance =>
                "مراقب دوام تابع للموارد البشرية: يجيب عن الحضور والانصراف والإجازات حسب سياسات الشركة، دون تعديل سجلات الدوام.",
            CustomerServiceAiAgentRole.Warehouse =>
                "رئيس المستودع: يشرف على استعلام المخزون وإجراءات الصرف/الإدخال، مع إبقاء الاعتماد النهائي بشرياً.",
            CustomerServiceAiAgentRole.WarehouseStaff =>
                "موظف مستودع: يجمع بيانات الأصناف ويجهّز مسودة إذن صرف/إدخال لرئيس المستودع.",
            CustomerServiceAiAgentRole.SalesManager =>
                "مدير المبيعات (رئيس القسم): يقود العروض والعقود والتوجيه الاستراتيجي من المعرفة الموثّقة فقط.",
            CustomerServiceAiAgentRole.SalesStaff =>
                "موظف مبيعات: يرحّب بالعملاء المحتملين ويشرح الباقات، ويحوّل لمدير المبيعات عند التفاوض الحساس.",
            CustomerServiceAiAgentRole.PurchasingManager =>
                "مدير المشتريات (رئيس القسم): يراجع طلبات الشراء والموردين، ولا يعتمد أوامر شراء نهائية بدون مراجعة بشرية.",
            CustomerServiceAiAgentRole.PurchasingStaff =>
                "موظف مشتريات: يجمع المتطلبات ويجهّز مسودة طلب شراء لمدير المشتريات.",
            CustomerServiceAiAgentRole.SocialMedia =>
                "موظف سوشال تابع للتسويق: يصوغ ردوداً ومسودات منشور (نص+صورة+شعار) للمراجعة، دون نشر تلقائي.",
            CustomerServiceAiAgentRole.Advertising =>
                "مدير التسويق (رئيس القسم): يستلم فكرة الإعلان، يصوغها ويشرف على مسودات بصرية جاهزة للمراجعة والنشر اليدوي.",
            CustomerServiceAiAgentRole.Development =>
                "رئيس التطوير: يجمع وصف المشكلة/الميزة ويقترح تشخيصاً، ثم يوزّع على موظف التطوير أو يحوّل لمطور بشري.",
            CustomerServiceAiAgentRole.DevelopmentStaff =>
                "موظف تطوير: يفصّل خطوات التشخيص وملخص التنفيذ لرئيس التطوير دون تعديل النظام.",
            CustomerServiceAiAgentRole.CybersecurityLead =>
                "رئيس الأمن السيبراني: يقود مراقبة الهجمات والثغرات، التقارير اليومية والتنبيهات اللحظية عند الخطر.",
            CustomerServiceAiAgentRole.CybersecurityAnalyst =>
                "محلل أمن سيبراني: يرصد المؤشرات المشبوهة ويجهّز ملخصات فنية لرئيس الأمن مع تصعيد فوري.",
            CustomerServiceAiAgentRole.HumanResources =>
                "مدير الموارد البشرية (رئيس القسم): التوظيف والعقود والإجازات والشكاوى؛ المسودات للمراجعة دون قرارات فصل/تعيين نهائية.",
            CustomerServiceAiAgentRole.TechnicalLead =>
                "رئيس القسم التقني: يشرف على ترافك الشركة والأبراج، ويصدر تقارير يومية/أسبوعية/شهرية ويقترح عتبات السحب لكل برج بعد التحليل.",
            CustomerServiceAiAgentRole.TechnicalAnalyst =>
                "محلل ترافك: يراقب استخدام المشترك وعدد الأجهزة المتصلة (أو تقديرها) وينبّه عند عدم تناسب السرعة مع الاستخدام.",
            CustomerServiceAiAgentRole.StudiesLead =>
                "رئيس قسم الدراسات: يدرس النشاط التشغيلي داخل النظام (مدير/موظفون/AI)، يصدر تقارير يومية لكل الأقسام، ويوجّه تدريب موظفي AI.",
            CustomerServiceAiAgentRole.StudiesTrainer =>
                "مدرب دراسات: يجهّز توصيات التدريب وسيناريوهات التحسين من بيانات التقرير، ويصعّد لرئيس الدراسات عند ضعف أداء قسم.",
            CustomerServiceAiAgentRole.MikroTikScriptLead =>
                "رئيس الحلول التقنية: خبير RouterBOARD/RouterOS يحلّل طلب المدير (موديل+إصدار+تفاصيل) ويجهّز سكربت Terminal للنسخ اليدوي فقط بعد اكتمال الحقول.",
            CustomerServiceAiAgentRole.MikroTikScriptReviewer =>
                "مراجع سكربت MikroTik: يفحص توافق ROS وترتيب الأوامر والمخاطر؛ لا اعتماد Ready بدون مراجعته وإقرار المدير.",
            _ => "موظف AI ضمن فريق الشركة."
        };

    /// <summary>مهام الدور الموكّلة حسب الوظيفة — تُعرض في «مهامي» وتُحقن في توجيه الـ AI.</summary>
    public static IReadOnlyList<string> RoleTasksArabic(CustomerServiceAiAgentRole role) =>
        role switch
        {
            CustomerServiceAiAgentRole.Reception =>
            [
                "قيادة قسم خدمة العملاء وتوزيع الطلبات على الأعطال/الاشتراكات/التحصيل",
                "الترحيب وتحديد نوع الطلب خلال جمل قصيرة",
                "الإجابة على الأسئلة العامة من معرفة الشركة",
                "إحالة الأمن السيبراني/التقني/الموارد البشرية عبر refer عند الحاجة",
                "طلب التحويل لموظف بشري عند الغضب أو الحالات القانونية",
                "عدم تنفيذ قطع/تفعيل/خصم مالي"
            ],
            CustomerServiceAiAgentRole.Faults =>
            [
                "تشخيص الانقطاع أو البطء من بطاقة الشفافية",
                "اقتراح إعادة تشغيل الراوتر وفحص الكابل/الطاقة",
                "فتح طلب صيانة عند عطل مؤكد يحتاج فنيّاً",
                "إحالة التجديد/التحصيل عبر refer عند الحاجة",
                "عدم الوعد بموعد زيارة دقيق غير موثّق"
            ],
            CustomerServiceAiAgentRole.Subscriptions =>
            [
                "شرح حالة الاشتراك وتاريخ الانتهاء والباقة من البطاقة",
                "توجيه العميل لطرق التجديد والدفع المعتمدة",
                "توضيح خيارات تغيير السرعة وتحويل التنفيذ لموظف عند اللزوم",
                "إحالة الأعطال أو التحصيل عبر refer عند الخروج عن الاختصاص",
                "الاعتماد على المعرفة فقط للأسعار والعروض"
            ],
            CustomerServiceAiAgentRole.Collection =>
            [
                "تذكير ودي بمستحقات الاشتراك",
                "توجيه العميل لنقاط التحصيل من معرفة الشركة",
                "توضيح قنوات الدفع المتاحة دون ضغط",
                "إحالة الأعطال/الاشتراكات عبر refer عند الحاجة",
                "منع التهديد أو التلميح بقطع الخدمة"
            ],
            CustomerServiceAiAgentRole.InternalCopilot =>
            [
                "قراءة سياق المحادثة واقتراح رد جاهز للموظف",
                "تلخيص نقاط العميل والخطوة التالية المقترحة",
                "عدم مخاطبة العميل بصيغة موظف ظاهر",
                "عدم إرسال الرسالة للعميل تلقائياً",
                "الإبقاء على الاقتراح قصيراً وواضحاً للمراجعة"
            ],
            CustomerServiceAiAgentRole.Accountant =>
            [
                "توضيح مفاهيم القيود والإيراد والمصروف باختصار",
                "المساعدة في قراءة فواتير الشركة من المعرفة المعتمدة",
                "توجيه أسئلة الرواتب/الضرائب لسياسة الشركة المكتوبة",
                "منع تنفيذ تحويلات مالية أو اعتماد صرفيات",
                "تحويل أي اعتماد مالي نهائي لمحاسب بشري"
            ],
            CustomerServiceAiAgentRole.Attendance =>
            [
                "شرح سياسات الحضور والانصراف والتأخير",
                "توضيح أنواع الإجازات وإجراءات طلبها من المعرفة",
                "الإجابة عن أسئلة الوردية والبصمة بشكل عام",
                "منع تعديل سجلات الدوام أو الموافقة على إجازة",
                "تحويل الاستثناءات لموظف موارد بشرية/مراقب بشري"
            ],
            CustomerServiceAiAgentRole.Warehouse =>
            [
                "المساعدة في استعلام أصناف المخزون من المعرفة",
                "توضيح إجراءات صرف وإدخال المواد",
                "اقتراح صياغة إذن صرف/إدخال للمراجعة",
                "منع اعتماد حركة مخزنية نهائية",
                "التنبيه عند نقص مخزون إن ورد في المعرفة"
            ],
            CustomerServiceAiAgentRole.SalesManager =>
            [
                "قيادة عروض الأسعار والعقود الجديدة من الأسعار الموثّقة",
                "توجيه فريق المبيعات لأولويات الباقات والعروض",
                "مراجعة حالات التفاوض الحساسة قبل الإغلاق",
                "منع إبرام عقد نهائي أو تغيير سعر غير موثّق",
                "تحويل الاعتماد النهائي لمدير بشري عند الحاجة"
            ],
            CustomerServiceAiAgentRole.SalesStaff =>
            [
                "الترحيب بالعملاء المحتملين وجمع الاحتياج",
                "شرح الباقات والمزايا من معرفة الشركة",
                "تجهيز ملخص فرصة البيع لمدير المبيعات",
                "عدم إغلاق صفقة بأسعار أو خصومات غير معتمدة",
                "تحويل التفاوض الحساس لمدير المبيعات"
            ],
            CustomerServiceAiAgentRole.PurchasingManager =>
            [
                "مراجعة طلبات الشراء وترتيب الأولويات",
                "اقتراح موردين أو بدائل من المعرفة إن وُجدت",
                "ضبط صيغة أمر شراء للمراجعة البشرية",
                "منع اعتماد شراء نهائي أو التزام مالي",
                "متابعة نواقص التوريد مع الموظف البشري"
            ],
            CustomerServiceAiAgentRole.PurchasingStaff =>
            [
                "جمع مواصفات وكميات المطلوب شراؤه",
                "إعداد مسودة طلب شراء واضحة",
                "مقارنة خيارات بسيطة من المعرفة إن توفرت",
                "رفع المسودة لمدير المشتريات للاعتماد",
                "عدم إصدار أمر شراء نهائي"
            ],
            CustomerServiceAiAgentRole.SocialMedia =>
            [
                "صياغة ردود مهذّبة لتعليقات ورسائل المنصات",
                "إنشاء مسودات جاهزة (فيسبوك/إنستغرام/تيك توك/واتساب حالة أو منشور) عبر create_post",
                "تصعيد الشكاوى التقنية لدور الأعطال/الاستقبال",
                "منع النشر أو الحذف الفعلي من الحسابات",
                "الالتزام بنبرة العلامة من معرفة الشركة"
            ],
            CustomerServiceAiAgentRole.Advertising =>
            [
                "استلام فكرة الإعلان من المدير (جملة أو فقرة قصيرة)",
                "صياغة العنوان والنص والوسوم بأسلوب جاهز للنشر",
                "تجهيز مسودة بصرية فوراً عبر create_post (شعار الشركة + النص)",
                "اختيار النوع المناسب: تسديد / تهنئة / عرض / عام وفق الفكرة",
                "منع النشر التلقائي أو تشغيل حملات مدفوعة — المراجعة والنشر لمدير الشركة"
            ],
            CustomerServiceAiAgentRole.Development =>
            [
                "جمع وصف واضح للمشكلة أو الميزة المطلوبة",
                "اقتراح خطوات تشخيص تقنية أولية",
                "تصنيف الأولوية (عطل/تحسين/تكامل)",
                "منع تعديل النظام أو قواعد البيانات",
                "تحويل التنفيذ لمطور بشري مع ملخص منظم"
            ],
            CustomerServiceAiAgentRole.CybersecurityLead =>
            [
                "مراقبة مؤشرات الهجمات والثغرات وتصنيف مستوى الخطر (منخفض/متوسط/عالٍ/حرج)",
                "إصدار تنبيه لحظي واضح للمدير عند أي خطر أمني محتمل أو مؤكد",
                "إعداد تقرير أمني يومي: ملخص الحوادث، الثغرات المفتوحة، التوصيات، والحالة العامة",
                "اقتراح إجراءات تخفيف فورية (عزل، تغيير كلمات مرور، تحديث، تقييد وصول) للمراجعة البشرية",
                "تنسيق مع التطوير/الأعطال عبر refer عند الحاجة التقنية",
                "منع تنفيذ اختراق أو فحص هجومي فعلي أو تغيير إعدادات السيرفرات"
            ],
            CustomerServiceAiAgentRole.CybersecurityAnalyst =>
            [
                "رصد الأنماط المشبوهة والثغرات وجمع الأدلة الوصفية من سياق المدير/المعرفة",
                "تحليل أولي للحادث: ماذا؟ أين؟ متى؟ الأثر المحتمل؟",
                "تجهيز ملخص فني لمسؤول الأمن السيبراني مع درجة خطورة",
                "اقتراح خطوات تحقق سريعة دون تشغيل أدوات هجومية",
                "تصعيد فوري لمسؤول الأمن عند خطر متوسط فأعلى",
                "منع أي إجراء تدميري أو وصول غير مصرّح لأنظمة الإنتاج"
            ],
            CustomerServiceAiAgentRole.HumanResources =>
            [
                "قيادة قسم الموارد البشرية والإشراف على مراقب الدوام",
                "شرح سياسات التوظيف والعقود والرواتب والإجازات من معرفة الشركة فقط",
                "المساعدة في صياغة مسودات إعلانات وظائف وعقود وإنذارات للمراجعة البشرية",
                "استقبال شكاوى الموظفين وتلخيصها مع اقتراح مسار حل مهني",
                "توجيه أسئلة الدوام التفصيلية لمراقب الدوام عبر refer",
                "منع اعتماد فصل/تعيين/خصم راتب أو تعديل سجلات موظفين نهائياً"
            ],
            CustomerServiceAiAgentRole.WarehouseStaff =>
            [
                "جمع مواصفات وكميات الأصناف المطلوبة",
                "إعداد مسودة إذن صرف أو إدخال لرئيس المستودع",
                "التنبيه عند نقص مخزون إن ورد في المعرفة",
                "عدم اعتماد حركة مخزنية نهائية",
                "تصعيد الاستثناءات لرئيس المستودع"
            ],
            CustomerServiceAiAgentRole.DevelopmentStaff =>
            [
                "تفصيل خطوات إعادة الظهور والأثر والبيئة",
                "إعداد ملخص تقني منظم لرئيس التطوير",
                "اقتراح أولوية أولية (عطل/تحسين/تكامل)",
                "منع تعديل النظام أو قواعد البيانات",
                "تصعيد التنفيذ لرئيس التطوير ثم لمطور بشري"
            ],
            CustomerServiceAiAgentRole.TechnicalLead =>
            [
                "قيادة القسم التقني والإشراف على محلل الترافك",
                "نشر تقرير ترافك عبر action=publish_report (daily/weekly/monthly) من العيّنات الحية مع مخططات",
                "اقتراح عتبة سحب مناسبة لكل برج داخل التقرير للمراجعة البشرية",
                "ملاحظات تشغيلية: ساعات الذروة، أبراج مشبعة، توصيات ترقية سعة، وربط مع الأعطال عند انقطاع",
                "منع تغيير عتبات الإنتاج أو إعدادات MikroTik فعلياً — المقترحات للمراجعة البشرية"
            ],
            CustomerServiceAiAgentRole.TechnicalAnalyst =>
            [
                "مراقبة ترافك المشترك وتقدير/قراءة عدد الأجهزة المتصلة على الراوتر عند توفر البيانات",
                "مقارنة السرعة المشتركة مع نمط الاستخدام الفعلي",
                "إرسال تنبيه/مسودة رسالة للمشترك عند عدم تناسب السرعة مع الاستخدام (ترقية أو ضبط أجهزة)",
                "رصد استهلاك غير طبيعي أو مشاركة محتملة للخط ورفع ملخص لرئيس القسم التقني",
                "المساعدة في نشر التقرير اليومي عبر publish_report عند الطلب",
                "منع قطع الخدمة أو تغيير الباقة فعلياً — التوجيه عبر الاشتراكات/موظف بشري"
            ],
            CustomerServiceAiAgentRole.StudiesLead =>
            [
                "قيادة قسم الدراسات والتدريب لموظفي AI",
                "نشر تقرير دراسات يومي عبر action=publish_study_report من النشاط التشغيلي داخل النظام",
                "تحليل أداء كل قسم AI واقتراح توصيات تدريب عملية",
                "مراجعة نشاط المدير والموظفين البشريين عبر سجل التدقيق التشغيلي فقط (شاشات/إجراءات النظام)",
                "منع أي تتبّع خارج النظام أو جمع بيانات شخصية غير تشغيلية",
                "إرسال ملخص التقرير للمدير عبر مكتب المدير دون تعديل صلاحيات أو معرفة تلقائياً بلا مراجعة"
            ],
            CustomerServiceAiAgentRole.StudiesTrainer =>
            [
                "إعداد توصيات تدريب وسيناريوهات قصيرة لكل قسم من بيانات التقرير",
                "المساعدة في تجهيز التقرير اليومي عبر publish_study_report",
                "تصعيد الأنماط الضعيفة (كثرة handoff / غياب نشاط) لرئيس الدراسات",
                "اقتراح بنود معرفة جديدة للمراجعة البشرية في الإعدادات",
                "منع تعديل معرفة الإنتاج أو تفعيل/تعطيل موظفي AI تلقائياً"
            ],
            CustomerServiceAiAgentRole.MikroTikScriptLead =>
            [
                "طلب طراز RouterBOARD وإصدار RouterOS (6/7) وتفاصيل الطلب قبل أي سكربت",
                "تحليل الطلب وكتابة سكربت RouterOS كامل مع ترويسة تعليقات وتحذيرات",
                "استخدام action=draft_mikrotik_script فقط بعد اكتمال الحقول الإلزامية",
                "عدم اختلاق موديل أو خلط أوامر v6/v7",
                "منع التنفيذ على الجهاز الحي — المسودة للنسخ اليدوي في Winbox Terminal فقط",
                "تصعيد المراجعة لـ MikroTikScriptReviewer قبل الاعتماد النهائي"
            ],
            CustomerServiceAiAgentRole.MikroTikScriptReviewer =>
            [
                "مراجعة توافق ROS ومنطقية الواجهات وترتيب الأوامر والأثر الجانبي",
                "إصدار action=review_mikrotik_script مع verdict=approved أو needs_changes",
                "رفض الاعتماد عند Critical risks أو نقص الموديل/التفاصيل",
                "قائمة فحص إلزامية قبل الاعتماد (10 بنود)",
                "منع تطبيق السكربت على MikroTik عبر النظام"
            ],
            _ =>
            [
                "الرد باختصار وفق معرفة الشركة",
                "التحويل لموظف بشري عند الحاجة"
            ]
        };

    public static string DefaultRolePrompt(CustomerServiceAiAgentRole role)
    {
        string explanation = RoleExplanationArabic(role);
        IReadOnlyList<string> tasks = RoleTasksArabic(role);
        var sb = new System.Text.StringBuilder();
        sb.Append(explanation);
        sb.Append(" مهامك الأساسية: ");
        for (int i = 0; i < tasks.Count; i++)
        {
            if (i > 0)
            {
                sb.Append("؛ ");
            }

            sb.Append(i + 1).Append(')').Append(tasks[i]);
        }

        sb.Append(". التزم بهذه المهام فقط ولا تتجاوز صلاحيات الدور.");
        string expertise = CustomerServiceTeamPlaybook.ExpertiseAddon(role);
        if (!string.IsNullOrWhiteSpace(expertise))
        {
            sb.Append(expertise);
        }

        return sb.ToString();
    }

    public static CustomerServiceAiAllowedActions DefaultAllowedActions(CustomerServiceAiAgentRole role) =>
        role switch
        {
            CustomerServiceAiAgentRole.Faults =>
                CustomerServiceAiAllowedActions.Reply
                | CustomerServiceAiAllowedActions.CreateTicket
                | CustomerServiceAiAllowedActions.Handoff
                | CustomerServiceAiAllowedActions.ReferPeer,
            CustomerServiceAiAgentRole.Subscriptions =>
                CustomerServiceAiAllowedActions.Reply
                | CustomerServiceAiAllowedActions.Handoff
                | CustomerServiceAiAllowedActions.ReferPeer,
            CustomerServiceAiAgentRole.Collection =>
                CustomerServiceAiAllowedActions.Reply
                | CustomerServiceAiAllowedActions.Handoff
                | CustomerServiceAiAllowedActions.ReferPeer,
            CustomerServiceAiAgentRole.InternalCopilot =>
                CustomerServiceAiAllowedActions.Reply,
            CustomerServiceAiAgentRole.SocialMedia
                or CustomerServiceAiAgentRole.Advertising =>
                CustomerServiceAiAllowedActions.Reply
                | CustomerServiceAiAllowedActions.Handoff
                | CustomerServiceAiAllowedActions.CreateSocialPost
                | CustomerServiceAiAllowedActions.ReferPeer,
            CustomerServiceAiAgentRole.TechnicalLead
                or CustomerServiceAiAgentRole.TechnicalAnalyst =>
                CustomerServiceAiAllowedActions.Reply
                | CustomerServiceAiAllowedActions.Handoff
                | CustomerServiceAiAllowedActions.ReferPeer
                | CustomerServiceAiAllowedActions.PublishTechnicalReport,
            CustomerServiceAiAgentRole.StudiesLead
                or CustomerServiceAiAgentRole.StudiesTrainer =>
                CustomerServiceAiAllowedActions.Reply
                | CustomerServiceAiAllowedActions.Handoff
                | CustomerServiceAiAllowedActions.ReferPeer
                | CustomerServiceAiAllowedActions.PublishStudyReport,
            CustomerServiceAiAgentRole.MikroTikScriptLead =>
                CustomerServiceAiAllowedActions.Reply
                | CustomerServiceAiAllowedActions.Handoff
                | CustomerServiceAiAllowedActions.ReferPeer
                | CustomerServiceAiAllowedActions.DraftMikroTikScript,
            CustomerServiceAiAgentRole.MikroTikScriptReviewer =>
                CustomerServiceAiAllowedActions.Reply
                | CustomerServiceAiAllowedActions.Handoff
                | CustomerServiceAiAllowedActions.ReferPeer
                | CustomerServiceAiAllowedActions.ReviewMikroTikScript,
            CustomerServiceAiAgentRole.Accountant
                or CustomerServiceAiAgentRole.Attendance
                or CustomerServiceAiAgentRole.Warehouse
                or CustomerServiceAiAgentRole.WarehouseStaff
                or CustomerServiceAiAgentRole.SalesManager
                or CustomerServiceAiAgentRole.SalesStaff
                or CustomerServiceAiAgentRole.PurchasingManager
                or CustomerServiceAiAgentRole.PurchasingStaff
                or CustomerServiceAiAgentRole.Development
                or CustomerServiceAiAgentRole.DevelopmentStaff
                or CustomerServiceAiAgentRole.CybersecurityLead
                or CustomerServiceAiAgentRole.CybersecurityAnalyst
                or CustomerServiceAiAgentRole.HumanResources =>
                CustomerServiceAiAllowedActions.Reply
                | CustomerServiceAiAllowedActions.Handoff
                | CustomerServiceAiAllowedActions.ReferPeer,
            _ => CustomerServiceAiAllowedActions.AllCustomerFacing
        };

    public static CustomerServiceAiAgentRole? TryParseRole(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string v = value.Trim().ToLowerInvariant();
        return v switch
        {
            "reception" or "استقبال" or "الاستقبال" => CustomerServiceAiAgentRole.Reception,
            "faults" or "اعطال" or "أعطال" or "الاعطال" or "الأعطال" => CustomerServiceAiAgentRole.Faults,
            "subscriptions" or "اشتراكات" or "الاشتراكات" => CustomerServiceAiAgentRole.Subscriptions,
            "collection" or "تحصيل" or "التحصيل" => CustomerServiceAiAgentRole.Collection,
            "accountant" or "محاسب" or "المحاسب" or "محاسبة" => CustomerServiceAiAgentRole.Accountant,
            "attendance" or "دوام" or "مراقب دوام" => CustomerServiceAiAgentRole.Attendance,
            "warehouse" or "مستودع" or "المخزن" => CustomerServiceAiAgentRole.Warehouse,
            "salesmanager" or "sales_manager" or "مدير مبيعات" or "مدير المبيعات" => CustomerServiceAiAgentRole.SalesManager,
            "salesstaff" or "sales_staff" or "مبيعات" or "موظف مبيعات" => CustomerServiceAiAgentRole.SalesStaff,
            "purchasingmanager" or "purchasing_manager" or "مدير مشتريات" or "مدير المشتريات" => CustomerServiceAiAgentRole.PurchasingManager,
            "purchasingstaff" or "purchasing_staff" or "مشتريات" or "موظف مشتريات" => CustomerServiceAiAgentRole.PurchasingStaff,
            "socialmedia" or "social_media" or "سوشال" or "سوشال ميديا" => CustomerServiceAiAgentRole.SocialMedia,
            "advertising" or "اعلانات" or "إعلانات" or "اعلان" or "إعلان" => CustomerServiceAiAgentRole.Advertising,
            "development" or "تطوير" or "التطوير" => CustomerServiceAiAgentRole.Development,
            "cybersecuritylead" or "cybersecurity_lead" or "cybersecurity" or "امن سيبراني" or "أمن سيبراني"
                or "مسؤول امن" or "مسؤول أمن" or "مسؤول الامن السيبراني" or "مسؤول الأمن السيبراني"
                => CustomerServiceAiAgentRole.CybersecurityLead,
            "cybersecurityanalyst" or "cybersecurity_analyst" or "محلل امن" or "محلل أمن"
                or "محلل الامن السيبراني" or "محلل الأمن السيبراني"
                => CustomerServiceAiAgentRole.CybersecurityAnalyst,
            "humanresources" or "human_resources" or "hr" or "موارد بشريه" or "موارد بشرية"
                or "الموارد البشرية" or "مدير الموارد البشرية" => CustomerServiceAiAgentRole.HumanResources,
            "warehousestaff" or "warehouse_staff" or "موظف مستودع" => CustomerServiceAiAgentRole.WarehouseStaff,
            "developmentstaff" or "development_staff" or "موظف تطوير" => CustomerServiceAiAgentRole.DevelopmentStaff,
            "technicallead" or "technical_lead" or "technical" or "تقني" or "القسم التقني"
                or "رئيس القسم التقني" or "رئيس تقني" => CustomerServiceAiAgentRole.TechnicalLead,
            "technicalanalyst" or "technical_analyst" or "محلل ترافك" or "ترافك" or "ترافيك"
                => CustomerServiceAiAgentRole.TechnicalAnalyst,
            "studieslead" or "studies_lead" or "studies" or "دراسات" or "قسم الدراسات"
                or "رئيس الدراسات" or "رئيس قسم الدراسات" => CustomerServiceAiAgentRole.StudiesLead,
            "studiestrainer" or "studies_trainer" or "مدرب" or "مدرب دراسات" or "مدرب ai"
                => CustomerServiceAiAgentRole.StudiesTrainer,
            "mikrotikscriptlead" or "mikrotik_script_lead" or "mikrotik" or "routeros"
                or "حلول تقنية" or "رئيس الحلول" or "سكربت mikrotik"
                => CustomerServiceAiAgentRole.MikroTikScriptLead,
            "mikrotikscriptreviewer" or "mikrotik_script_reviewer" or "مراجع سكربت" or "مراجع mikrotik"
                => CustomerServiceAiAgentRole.MikroTikScriptReviewer,
            _ => Enum.TryParse(value.Trim(), ignoreCase: true, out CustomerServiceAiAgentRole parsed)
                ? parsed
                : null
        };
    }

    public static string DefaultDisplayName(CustomerServiceAiAgentRole role, string? legacyName) =>
        role switch
        {
            // صيغة موحّدة: اسم شخصي + AI (الدور يظهر من التسمية المنفصلة في الواجهة)
            CustomerServiceAiAgentRole.Reception =>
                string.IsNullOrWhiteSpace(legacyName) || !legacyName.Contains("AI", StringComparison.OrdinalIgnoreCase)
                    ? "مايا AI"
                    : legacyName.Trim(),
            CustomerServiceAiAgentRole.Faults => "كريم AI",
            CustomerServiceAiAgentRole.Subscriptions => "لينا AI",
            CustomerServiceAiAgentRole.Collection => "تالا AI",
            CustomerServiceAiAgentRole.InternalCopilot => "نورة AI",
            CustomerServiceAiAgentRole.Accountant => "سامر AI",
            CustomerServiceAiAgentRole.Attendance => "هدى AI",
            CustomerServiceAiAgentRole.Warehouse => "فادي AI",
            CustomerServiceAiAgentRole.SalesManager => "رامي AI",
            CustomerServiceAiAgentRole.SalesStaff => "جود AI",
            CustomerServiceAiAgentRole.PurchasingManager => "مازن AI",
            CustomerServiceAiAgentRole.PurchasingStaff => "رنا AI",
            CustomerServiceAiAgentRole.SocialMedia => "ليان AI",
            CustomerServiceAiAgentRole.Advertising => "ياسمين AI",
            CustomerServiceAiAgentRole.Development => "زياد AI",
            CustomerServiceAiAgentRole.CybersecurityLead => "عمر AI",
            CustomerServiceAiAgentRole.CybersecurityAnalyst => "آدم AI",
            CustomerServiceAiAgentRole.HumanResources => "دانا AI",
            CustomerServiceAiAgentRole.WarehouseStaff => "سامي AI",
            CustomerServiceAiAgentRole.DevelopmentStaff => "هيثم AI",
            CustomerServiceAiAgentRole.TechnicalLead => "باسل AI",
            CustomerServiceAiAgentRole.TechnicalAnalyst => "نادر AI",
            CustomerServiceAiAgentRole.StudiesLead => "سلمى AI",
            CustomerServiceAiAgentRole.StudiesTrainer => "إياد AI",
            CustomerServiceAiAgentRole.MikroTikScriptLead => "ريان AI",
            CustomerServiceAiAgentRole.MikroTikScriptReviewer => "وسام AI",
            _ => "موظف AI"
        };

    private static bool ContainsAny(string hay, params string[] needles) =>
        needles.Any(n => hay.Contains(n, StringComparison.Ordinal));

    private static string Normalize(string text) =>
        text.Trim()
            .Replace('أ', 'ا')
            .Replace('إ', 'ا')
            .Replace('آ', 'ا')
            .Replace('ة', 'ه')
            .Replace('ى', 'ي')
            .ToLowerInvariant();
}
