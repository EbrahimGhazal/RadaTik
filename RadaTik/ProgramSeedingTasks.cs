using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.CompanySettings;

namespace RadaTik;

internal static class ProgramSeedingTasks
{
    public static async Task CreateDefaultRolesAndSeedData(IServiceProvider serviceProvider)
    {
        using IServiceScope scope = serviceProvider.CreateScope();
        ILogger<Program> logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        RoleManager<IdentityRole> roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        UserManager<ApplicationUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        if (!await EnsureIdentityTablesReadyAsync(db, logger))
        {
            logger.LogCritical(
                "تعذر التأكد من جداول Identity (AspNetRoles/AspNetUsers). لن تُنشأ الأدوار أو حساب مدير النظام. نفّذ: dotnet ef database update");
            return;
        }

        try
        {
            string[] roleNames =
            {
                RoleNames.SystemAdministrator,
                RoleNames.NetworkAdministrator,
                RoleNames.CompanyEmployee,
                RoleNames.SystemEmployee,
                RoleNames.EmployeeLegacy,
                RoleNames.CollectionPoint,
                RoleNames.Client,
                RoleNames.RegulatoryViewer
            };

            foreach (string roleName in roleNames)
            {
                if (await roleManager.RoleExistsAsync(roleName))
                {
                    continue;
                }

                IdentityResult createResult = await roleManager.CreateAsync(new IdentityRole(roleName));
                if (!createResult.Succeeded)
                {
                    logger.LogWarning(
                        "تعذر إنشاء الدور {RoleName}: {Errors}",
                        roleName,
                        string.Join("; ", createResult.Errors.Select(e => e.Description)));
                }
            }

            await DefaultSystemAdministratorAccountBootstrap.EnsureWhenIdentityTablesExistAsync(
                db,
                userManager,
                roleManager,
                logger);

            await SeedDefaultPermissions(db);
            await SeedDefaultPaymentMethods(db);
            await SeedDefaultSystemFeaturePricing(db);
            await SeedCompanyBusinessModulesAsync(db, logger);
            await SeedAiAgentRolePricingAsync(db, logger);

            IUsageBasedSubscriptionChargeService usageCharge =
                scope.ServiceProvider.GetRequiredService<IUsageBasedSubscriptionChargeService>();
            await EnsureAllMainCompanyNetworksFullEntitlementsAsync(db, usageCharge, logger);

            CompanySettingsService companySettings =
                scope.ServiceProvider.GetRequiredService<CompanySettingsService>();
            await BackfillLegacyCompanySettingsAsync(companySettings, logger);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "فشل إنشاء الأدوار أو البذور الأساسية بعد التحقق من الجداول.");
        }
    }

    /// <summary>
    /// يفعّل تهيئة إعدادات الشركة للشركات التي وُجدت قبل إضافة الخدمة (ملكية فردية مكتملة).
    /// </summary>
    private static async Task BackfillLegacyCompanySettingsAsync(
        CompanySettingsService companySettings,
        ILogger logger)
    {
        try
        {
            int activated = await companySettings.BackfillLegacyCompaniesAsync();
            if (activated > 0)
            {
                logger.LogInformation(
                    "تم تفعيل إعدادات الشركة تلقائياً لـ {Count} شركة قديمة (قبل إضافة الخدمة).",
                    activated);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر تفعيل إعدادات الشركة للشركات القديمة.");
        }
    }

    /// <summary>
    /// يفعّل جميع خدمات النظام لكل شبكة شركة رئيسية (المدراء الحاليون والجديدون عبر الشبكة).
    /// </summary>
    private static async Task EnsureAllMainCompanyNetworksFullEntitlementsAsync(
        ApplicationDbContext db,
        IUsageBasedSubscriptionChargeService usageChargeService,
        ILogger logger)
    {
        try
        {
            List<int> companyNetworkIds = await db.Networks
                .AsNoTracking()
                .Where(n => n.ParentNetworkId == null)
                .Select(n => n.Id)
                .ToListAsync();

            foreach (int networkId in companyNetworkIds)
            {
                try
                {
                    await CompanySubscriptionBootstrap.EnsureFullCompanyEntitlementsAsync(
                        db,
                        usageChargeService,
                        networkId,
                        logger);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex,
                        "تعذر تفعيل جميع الخدمات للشبكة الرئيسية #{NetworkId}",
                        networkId);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر بذر تفعيل الخدمات الكامل لشبكات الشركات.");
        }
    }

    private static async Task<bool> EnsureIdentityTablesReadyAsync(ApplicationDbContext db, ILogger logger)
    {
        if (await DefaultSystemAdministratorAccountBootstrap.IdentityTablesExistAsync(db))
        {
            return true;
        }

        logger.LogWarning("جداول Identity غير مكتملة. إعادة محاولة تطبيق الهجرات...");
        try
        {
            await db.Database.MigrateAsync();
            await SchemaColumnRepair.EnsurePendingColumnsAsync(db, logger);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "فشل تطبيق الهجرات عند محاولة إنشاء جداول Identity.");
            return false;
        }

        if (await DefaultSystemAdministratorAccountBootstrap.IdentityTablesExistAsync(db))
        {
            return true;
        }

        logger.LogCritical(
            "جداول AspNetRoles/AspNetUsers غير موجودة بعد الهجرات. تحقق من سلسلة الهجرات وقاعدة البيانات.");
        return false;
    }

    private static async Task SeedDefaultPermissions(ApplicationDbContext db)
    {
        try
        {
            List<(string Key, string DisplayName, string Category)> defaults = new List<(string Key, string DisplayName, string Category)>
            {
                ("Sectors.View", "المرسلات (القطاعات) - عرض", "المرسلات"),
                ("Sectors.Create", "المرسلات (القطاعات) - إضافة", "المرسلات"),
                ("Sectors.Edit", "المرسلات (القطاعات) - تعديل", "المرسلات"),
                ("Sectors.Delete", "المرسلات (القطاعات) - حذف", "المرسلات"),

                ("Receivers.View", "المستقبلات - عرض", "المستقبلات"),
                ("Receivers.Create", "المستقبلات - إضافة", "المستقبلات"),
                ("Receivers.Edit", "المستقبلات - تعديل", "المستقبلات"),
                ("Receivers.Delete", "المستقبلات - حذف", "المستقبلات"),

                ("Clients.View", "العملاء - عرض", "العملاء"),
                ("Clients.Create", "العملاء - إضافة", "العملاء"),
                ("Clients.Edit", "العملاء - تعديل", "العملاء"),
                ("Clients.Delete", "العملاء - حذف", "العملاء"),
                ("Clients.ImportFromServer", "العملاء - استيراد من السيرفر", "العملاء"),
                ("Clients.ImportInfo", "العملاء - استيراد معلومات من ملف", "العملاء"),
                ("Clients.Freeze", "العملاء - تجميد/تفعيل", "العملاء"),
                ("Clients.Renew", "العملاء - تجديد اشتراك", "العملاء"),
                ("Clients.CourtesyExtend", "العملاء - تمديد مجاملاتي", "العملاء"),
                ("Clients.ChangeSpeed", "العملاء - تعديل السرعة/البروفايل", "العملاء"),
                ("Clients.SetExpiration", "العملاء - تعديل تاريخ الانتهاء", "العملاء"),
                ("Clients.CopyToTower", "العملاء - نقل/نسخ إلى برج", "العملاء"),
                ("Clients.WalletTopUp", "العملاء - شحن رصيد", "العملاء"),
                ("Clients.Export", "العملاء - تصدير Excel/PDF", "العملاء"),
                ("Clients.ManageVip", "العملاء - تعيين VIP من الشريط", "العملاء"),
                ("Clients.RevealPasswords", "العملاء - كشف كلمات السر من لوحة التفاصيل", "العملاء"),
                ("Clients.SyncMikroTik", "العملاء - مزامنة حساب مشترك", "العملاء"),

                ("MikroTikServers.View", "المخدمات - عرض", "المخدمات"),
                ("MikroTikServers.Create", "المخدمات - إضافة", "المخدمات"),
                ("MikroTikServers.Edit", "المخدمات - تعديل", "المخدمات"),
                ("MikroTikServers.Delete", "المخدمات - حذف", "المخدمات"),
                ("MikroTikServers.Manage", "المخدمات - إدارة (قديم)", "المخدمات"),

                ("Requests.View", "إدارة الطلبات - عرض", "الطلبات"),
                ("MaintenanceRequests.Manage", "طلبات الصيانة - إدارة/معالجة", "الطلبات"),
                ("SpeedChange.Approve", "طلبات تغيير السرعة - موافقة أو رفض", "الطلبات"),
                ("SpeedChange.Implement", "طلبات تغيير السرعة - تنفيذ التغيير", "الطلبات"),

                ("MaintenancePricing.View", "تسعير الصيانة - عرض", "التسعير"),
                ("MaintenancePricing.Manage", "تسعير الصيانة - إدارة", "التسعير"),
                ("PriceOffers.View", "عروض الأسعار - عرض", "التسعير"),
                ("PriceOffers.Manage", "عروض الأسعار - إنشاء وتطبيق", "التسعير"),
                ("MaintenanceInvoices.View", "فواتير الصيانة - عرض", "الطلبات"),
                ("MaintenanceInvoices.Pay", "فواتير الصيانة - تسديد", "الطلبات"),

                ("Warehouse.View", "المستودع - عرض الأصناف والحركات", "المستودع"),
                ("Warehouse.Manage", "المستودع - إدارة (وارد/صادر/تصحيح)", "المستودع"),
                ("WarehouseStocktake.Manage", "جرد المستودع - تنفيذ واعتماد", "المستودع"),
                ("MaterialPurchase.View", "فواتير شراء المواد - عرض", "المشتريات"),
                ("MaterialPurchase.Manage", "فواتير شراء المواد - إنشاء وتعديل", "المشتريات"),
                ("MaterialSales.View", "فواتير بيع المواد - عرض", "المبيعات"),
                ("MaterialSales.Manage", "فواتير بيع المواد - إنشاء وتعديل", "المبيعات"),

                ("MoneyDiary.View", "دفتر الإيراد والمصروف - عرض", "المالية"),
                ("MoneyDiary.Manage", "دفتر الإيراد والمصروف - تسجيل واعتماد", "المالية"),
                ("FinancialReconciliation.View", "الجرد المالي - عرض", "المالية"),
                ("Payroll.View", "رواتب الموظفين - عرض", "المالية"),
                ("Payroll.Manage", "رواتب الموظفين - إدارة الدفعات", "المالية"),
                ("Payroll.WalletTopUp.Request", "محفظة الموظف - طلب تغذية", "المالية"),
                ("Payroll.WalletTopUp.Manage", "محفظة الموظف - إدارة التغذية", "المالية"),

                ("Erp.View", "نظام ERP - عرض", "ERP"),
                ("Erp.Manage", "نظام ERP - إدارة", "ERP"),

                ("CompanyDashboard.View", "لوحة الشركة - عرض", "البداية"),
                ("Operations.View", "مركز العمليات - عرض", "البداية"),

                ("SubscriberContract.View", "عقد الانضمام - عرض", "المشتركون"),
                ("SubscriberContract.Manage", "عقد الانضمام - تعديل", "المشتركون"),
                ("InstallationInvoices.View", "فواتير التجهيز - عرض", "المشتركون"),
                ("InstallationInvoices.Manage", "فواتير التجهيز - تحصيل", "المشتركون"),
                ("InstallationPricing.View", "تسعير التجهيز - عرض", "المشتركون"),
                ("InstallationPricing.Manage", "تسعير التجهيز - تعديل", "المشتركون"),
                ("ClientPresence.View", "صفحات التواصل - عرض", "المشتركون"),
                ("ClientPresence.Manage", "صفحات التواصل - إدارة", "المشتركون"),

                ("PasswordResets.View", "استعادة كلمة المرور - عرض", "الطلبات"),
                ("PasswordResets.Manage", "استعادة كلمة المرور - تنفيذ", "الطلبات"),
                ("EmployeeApprovals.View", "موافقات الموظفين - عرض", "الطلبات"),
                ("EmployeeApprovals.Manage", "موافقات الموظفين - اعتماد", "الطلبات"),

                ("CustomerService.Inbox", "صندوق محادثات AI - استخدام", "الذكاء الاصطناعي"),
                ("CustomerService.Social", "منشورات السوشال - عرض", "الذكاء الاصطناعي"),
                ("CustomerService.Social.Manage", "منشورات السوشال - إدارة", "الذكاء الاصطناعي"),
                ("CustomerService.Agents", "موظفو AI - عرض", "الذكاء الاصطناعي"),
                ("CustomerService.Agents.Manage", "موظفو AI - إعداد", "الذكاء الاصطناعي"),
                ("CustomerService.Training", "تدريب AI - عرض", "الذكاء الاصطناعي"),
                ("CustomerService.Training.Manage", "تدريب AI - تعديل", "الذكاء الاصطناعي"),
                ("CustomerService.Desk", "مكتب مدير AI - استخدام", "الذكاء الاصطناعي"),
                ("CustomerService.Report", "تقرير فريق AI - عرض", "الذكاء الاصطناعي"),
                ("CustomerService.TechnicalReports", "التقارير التقنية AI - عرض", "الذكاء الاصطناعي"),
                ("CustomerService.TechnicalReports.Manage", "التقارير التقنية AI - إنشاء", "الذكاء الاصطناعي"),
                ("CustomerService.StudyReports", "تقارير الدراسات AI - عرض", "الذكاء الاصطناعي"),
                ("CustomerService.StudyReports.Manage", "تقارير الدراسات AI - إنشاء", "الذكاء الاصطناعي"),
                ("CustomerService.MikroTikScripts", "سكربتات MikroTik AI - عرض", "الذكاء الاصطناعي"),
                ("CustomerService.MikroTikScripts.Manage", "سكربتات MikroTik AI - إنشاء وتطبيق", "الذكاء الاصطناعي"),
                ("CustomerService.Workforce", "تنظيم عمل AI - عرض", "الذكاء الاصطناعي"),
                ("CustomerService.Workforce.Manage", "تنظيم عمل AI - إدارة", "الذكاء الاصطناعي"),
                ("CustomerService.Settings", "إعدادات AI - عرض", "الذكاء الاصطناعي"),
                ("CustomerService.Settings.Manage", "إعدادات AI - حفظ", "الذكاء الاصطناعي"),

                ("AntennaCalibration.View", "معايرة الهوائي - استخدام", "الشبكة"),

                ("Network.View", "إعدادات الشبكة - عرض", "الشبكة"),
                ("Network.Manage", "إعدادات الشبكة - تعديل", "الشبكة"),
                ("Profiles.View", "باقات السرعة - عرض", "الشبكة"),
                ("Profiles.Manage", "باقات السرعة - إدارة", "الشبكة"),
                ("MikroTikTraffic.View", "مراقبة الترافك - عرض", "الشبكة"),
                ("MikroTikProgramming.View", "برمجة MikroTik - عرض وتنزيل", "الشبكة"),
                ("MikroTikProgramming.Generate", "برمجة MikroTik - توليد سكربت", "الشبكة"),
                ("MikroTikProgramming.Manage", "برمجة MikroTik - حذف المشاريع", "الشبكة"),
                ("Sectors.RadioEngineering", "المرسلات - التحكم الراديوي", "الشبكة"),
                ("Sectors.RadioMonitoring", "المرسلات - مراقبة القطاعات", "الشبكة"),

                ("Wallet.View", "محفظة الشركة - عرض", "المالية"),
                ("Wallet.TopUp", "محفظة الشركة - طلب تعبئة", "المالية"),
                ("ClientWalletTopUp.View", "تغذية رصيد المشتركين - عرض", "المالية"),
                ("ClientWalletTopUp.Manage", "تغذية رصيد المشتركين - اعتماد", "المالية"),
                ("CashBox.View", "الصندوق النقدي - عرض", "المالية"),
                ("CashBox.Manage", "الصندوق النقدي - حركة", "المالية"),
                ("Receipts.View", "سجل القبض - عرض", "المالية"),
                ("CompanyBusiness.View", "نظرة أعمال الشركة - عرض", "المالية"),
                ("CollectionPointRenewals.View", "تجديد نقاط التحصيل - عرض", "المالية"),
                ("CollectionPointRenewals.Manage", "تجديد نقاط التحصيل - معالجة", "المالية"),
                ("RenewalReminders.View", "تذكير التجديد - عرض", "المالية"),
                ("RenewalReminders.Manage", "تذكير التجديد - تعديل", "المالية"),

                ("Erp.Dossier.View", "أضابير ERP - عرض", "ERP"),
                ("Erp.Customers.View", "عملاء ERP - عرض", "ERP"),
                ("Erp.Customers.Manage", "عملاء ERP - إدارة", "ERP"),
                ("Erp.Suppliers.View", "موردو ERP - عرض", "ERP"),
                ("Erp.Suppliers.Manage", "موردو ERP - إدارة", "ERP"),
                ("Erp.Tasks.View", "مهام ERP - عرض", "ERP"),
                ("Erp.Tasks.Manage", "مهام ERP - إدارة", "ERP"),
                ("Erp.Rewards.View", "مكافآت ERP - عرض", "ERP"),
                ("Erp.Rewards.Manage", "مكافآت ERP - إدارة", "ERP"),
                ("Erp.Accounting.View", "محاسبة ERP - عرض", "ERP"),
                ("Erp.Accounting.Manage", "محاسبة ERP - إدارة", "ERP"),
                ("Erp.Reports.View", "تقارير ERP - عرض", "ERP"),

                ("Reports.View", "تقارير الشبكة - عرض", "التقارير"),
                ("Reports.Export", "تقارير الشبكة - تصدير", "التقارير"),
                ("Reports.Manage", "تقارير الشبكة - قوالب", "التقارير"),
                ("CompanySubscription.View", "الخدمات والاشتراك - عرض", "التقارير"),
                ("CompanySubscription.Manage", "الخدمات والاشتراك - طلب", "التقارير"),

                ("Employees.View", "الموظفون - عرض", "الفريق"),
                ("Employees.Manage", "الموظفون - إدارة الصلاحيات", "الفريق"),
                ("CollectionPointAccounts.View", "نقاط التحصيل - عرض", "الفريق"),
                ("CollectionPointAccounts.Manage", "نقاط التحصيل - إدارة", "الفريق"),
                ("PortalAccounts.View", "حسابات البوابة - عرض", "الفريق"),
                ("CompanySettings.View", "إعدادات الشركة - عرض", "الفريق"),
                ("CompanySettings.Manage", "إعدادات الشركة - تعديل", "الفريق"),
                ("CompanySettings.Approvals", "إعدادات الشركة - موافقات", "الفريق"),
                ("CustomServices.View", "الخدمات المخصصة - عرض", "خدمات إضافية"),
                ("CustomServices.Manage", "الخدمات المخصصة - إدارة", "خدمات إضافية"),
            };

            List<string> existingKeys = await db.Permissions.Select(p => p.Key).ToListAsync();
            HashSet<string> existingSet = existingKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);

            List<Permission> toAdd = defaults
                .Where(p => !existingSet.Contains(p.Key))
                .Select(p => new Permission
                {
                    Key = p.Key,
                    DisplayName = p.DisplayName,
                    Category = p.Category
                })
                .ToList();

            if (toAdd.Count > 0)
            {
                db.Permissions.AddRange(toAdd);
                await db.SaveChangesAsync();
                await InheritEmployeePageGrantsAsync(db, toAdd.Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"تعذر إنشاء الصلاحيات الافتراضية: {ex.Message}");
        }
    }

    /// <summary>
    /// عند إضافة صلاحيات صفحات كانت سابقاً ضمن صلاحية أوسع، تُمنح مرة واحدة لمن يملك المصدر حتى لا ينقطع عمله.
    /// </summary>
    private static async Task InheritEmployeePageGrantsAsync(ApplicationDbContext db, HashSet<string> addedKeys)
    {
        (string Source, string[] Targets)[] rules =
        [
            ("Sectors.View", ["Sectors.RadioEngineering", "Sectors.RadioMonitoring"]),
            ("Receivers.View", ["AntennaCalibration.View"]),
            ("MikroTikServers.View", ["MikroTikProgramming.View"]),
            ("MikroTikServers.Edit", ["MikroTikProgramming.Generate"]),
            ("Clients.View", ["CustomerService.Inbox", "CustomerService.Social"]),
            ("Clients.Edit", [
                "Clients.ManageVip",
                "Clients.RevealPasswords",
                "Clients.Freeze",
                "Clients.Renew",
                "Clients.CourtesyExtend",
                "Clients.ChangeSpeed",
                "Clients.SetExpiration",
                "Clients.WalletTopUp",
                "Clients.Export"
                // لا يشمل ImportInfo / CopyToTower / SyncMikroTik — تتطلب منحاً صريحاً
            ]),
            ("CustomerService.Report", [
                "CustomerService.TechnicalReports",
                "CustomerService.StudyReports",
                "CustomerService.MikroTikScripts"
            ]),
            ("CustomerService.Agents", ["CustomerService.Workforce"]),
            ("CustomerService.Agents.Manage", ["CustomerService.Workforce.Manage"]),
            ("Erp.View", [
                "Erp.Dossier.View", "Erp.Customers.View", "Erp.Suppliers.View", "Erp.Tasks.View",
                "Erp.Rewards.View", "Erp.Accounting.View", "Erp.Reports.View"
            ]),
            ("Erp.Manage", [
                "Erp.Customers.Manage", "Erp.Suppliers.Manage", "Erp.Tasks.Manage",
                "Erp.Rewards.Manage", "Erp.Accounting.Manage"
            ])
        ];

        foreach ((string Source, string[] Targets) rule in rules)
        {
            // إن أُضيف أي مفتاح جديد من القاعدة: امنح كل أهداف القاعدة الناقصة
            // (مثلاً RevealPasswords الجديد يوسّع Edit إلى Freeze/Renew دون ImportInfo/CopyToTower).
            List<string> touchedTargets = rule.Targets.Where(addedKeys.Contains).ToList();
            if (touchedTargets.Count == 0)
            {
                continue;
            }

            Permission? source = await db.Permissions.FirstOrDefaultAsync(p => p.Key == rule.Source);
            if (source == null)
            {
                continue;
            }

            List<Permission> targets = await db.Permissions
                .Where(p => rule.Targets.Contains(p.Key))
                .ToListAsync();
            if (targets.Count == 0)
            {
                continue;
            }

            List<string> userIds = await db.UserPermissions
                .Where(up => up.PermissionId == source.Id)
                .Select(up => up.UserId)
                .Distinct()
                .ToListAsync();
            if (userIds.Count == 0)
            {
                continue;
            }

            List<int> targetIds = targets.Select(p => p.Id).ToList();
            List<UserPermission> existing = await db.UserPermissions
                .Where(up => userIds.Contains(up.UserId) && targetIds.Contains(up.PermissionId))
                .ToListAsync();
            HashSet<string> have = existing
                .Select(up => up.UserId + ":" + up.PermissionId)
                .ToHashSet(StringComparer.Ordinal);

            foreach (string userId in userIds)
            {
                foreach (Permission target in targets)
                {
                    if (have.Contains(userId + ":" + target.Id))
                    {
                        continue;
                    }

                    db.UserPermissions.Add(new UserPermission
                    {
                        UserId = userId,
                        PermissionId = target.Id,
                        CreatedAt = DateTime.Now
                    });
                }
            }
        }

        await db.SaveChangesAsync();
    }

    private static async Task SeedDefaultPaymentMethods(ApplicationDbContext db)
    {
        try
        {
            List<(string Name, int Order, bool IsCash)> defaults = new List<(string Name, int Order, bool IsCash)>
            {
                ("كاش", 0, true),
                ("نقدي", 1, true),
                ("دفع مباشر", 2, false),
                ("شام كاش", 3, false),
                ("بنك", 4, false),
                ("بنك بيمو", 5, false),
                ("بنك البركة", 6, false)
            };

            List<string> existingNames = await db.PaymentMethods.Select(m => m.Name).ToListAsync();
            HashSet<string> existingSet = existingNames.ToHashSet(StringComparer.OrdinalIgnoreCase);

            List<PaymentMethod> toAdd = defaults
                .Where(x => !existingSet.Contains(x.Name))
                .Select(x => new PaymentMethod
                {
                    Name = x.Name,
                    DisplayOrder = x.Order,
                    IsActive = true,
                    IsCash = x.IsCash,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                })
                .ToList();

            if (toAdd.Count > 0)
            {
                db.PaymentMethods.AddRange(toAdd);
                await db.SaveChangesAsync();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"تعذر إنشاء طرق الدفع الافتراضية: {ex.Message}");
        }
    }

    private static async Task SeedDefaultSystemFeaturePricing(ApplicationDbContext db)
    {
        try
        {
            List<(string FeatureKey, PricingChargeUnit Unit, decimal AmountSyp, decimal AmountUsd, bool IsActive)> defaults = new List<(string FeatureKey, PricingChargeUnit Unit, decimal AmountSyp, decimal AmountUsd, bool IsActive)>
            {
                (FeatureKeys.CollectionCommission, PricingChargeUnit.PercentOfCollectedAmount, 0m, 0m, true),
                (FeatureKeys.MaintenanceTransportFee, PricingChargeUnit.Flat, 0m, 0m, true),
                (FeatureKeys.MaintenanceCommission, PricingChargeUnit.Flat, 0m, 0m, true),
                (FeatureKeys.PayrollWalletTransferCommission, PricingChargeUnit.PerRequest, 0m, 0m, true)
            };

            foreach ((string FeatureKey, PricingChargeUnit Unit, decimal AmountSyp, decimal AmountUsd, bool IsActive) d in defaults)
            {
                bool exists = await db.FeaturePricings.AnyAsync(p =>
                    p.FeatureKey == d.FeatureKey &&
                    p.BillingPeriod == PricingBillingPeriod.OneTime);
                if (exists)
                {
                    continue;
                }

                db.FeaturePricings.Add(new FeaturePricing
                {
                    FeatureKey = d.FeatureKey,
                    BillingPeriod = PricingBillingPeriod.OneTime,
                    ChargeUnit = d.Unit,
                    AmountSYP = d.AmountSyp,
                    AmountUSD = d.AmountUsd,
                    Currency = PricingCurrency.SYP_New,
                    IsActive = d.IsActive,
                    Notes = "Auto-seeded default",
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });
            }

            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"تعذر إنشاء التسعير الافتراضي: {ex.Message}");
        }
    }

    private static async Task SeedCompanyBusinessModulesAsync(ApplicationDbContext db, ILogger logger)
    {
        try
        {
            (string Key, string Title, string Description)[] modules =
            [
                (FeatureKeys.Warehouse, "المستودع", "إدارة أصناف المخزون وحركات الوارد/الصادر والجرد، مع فواتير شراء وبيع المواد وربط اختياري بعمليات التركيب والصيانة — منفصل عن المحفظة والصندوق."),
                (FeatureKeys.MoneyDiary, "دفتر الإيراد والمصروف", "تسجيل يومي لما دخل وخرج نقداً أو بنكياً، مع مطابقة مالية بسيطة تساعد مدير الشركة على متابعة السيولة دون محاسبة معقّدة."),
                (FeatureKeys.Payroll, "رواتب الموظفين", "إدارة رواتب الموظفين والدفعات الشهرية وتغذية محافظ الموظفين من محفظة الشركة — سجل مستقل عن دفتر الإيراد والمصروف."),
                (FeatureKeys.Erp, "نظام ERP متكامل", "بوابة موحّدة لإدارة العملاء والموردين والمهام والمكافآت والعقوبات والمحاسبة والتقارير، مع ربط اختياري بالمستودع ودفتر الإيراد والرواتب.")
            ];

            // برمجة MikroTik تُسعَّر كوحدة مستقلة ولا تُشترك تلقائياً للشركات الحالية.
            bool hasProgrammingInfo = await db.FeaturePublicInfos.AnyAsync(f => f.FeatureKey == FeatureKeys.MikroTikProgramming);
            if (!hasProgrammingInfo)
            {
                db.FeaturePublicInfos.Add(new FeaturePublicInfo
                {
                    FeatureKey = FeatureKeys.MikroTikProgramming,
                    DetailHtml = "<p><strong>برمجة MikroTik</strong></p><p>معالج يولّد سكربت RouterOS وتعليمات التنفيذ. المنصة لا تتصل بالراوتر ولا تعدّل إعداداته.</p>",
                    PricingPolicyHtml = ServiceCatalogDocumentationHelper.BuildDefaultPricingPolicyHtml("برمجة MikroTik"),
                    RenewalPolicyHtml = ServiceCatalogDocumentationHelper.BuildDefaultRenewalPolicyHtml("برمجة MikroTik"),
                    UpdatedAt = DateTime.UtcNow
                });
            }

            bool hasProgrammingPricing = await db.FeaturePricings.AnyAsync(p =>
                p.FeatureKey == FeatureKeys.MikroTikProgramming && p.BillingPeriod == PricingBillingPeriod.Monthly);
            if (!hasProgrammingPricing)
            {
                db.FeaturePricings.Add(new FeaturePricing
                {
                    FeatureKey = FeatureKeys.MikroTikProgramming,
                    BillingPeriod = PricingBillingPeriod.Monthly,
                    ChargeUnit = PricingChargeUnit.PerNetwork,
                    AmountSYP = 0m,
                    AmountUSD = 0m,
                    Currency = PricingCurrency.SYP_New,
                    IsActive = true,
                    Notes = "MikroTik programming module (auto-seeded, price set by system admin)",
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });
            }

            foreach ((string key, string title, string description) in modules)
            {
                bool hasInfo = await db.FeaturePublicInfos.AnyAsync(f => f.FeatureKey == key);
                if (!hasInfo)
                {
                    db.FeaturePublicInfos.Add(new FeaturePublicInfo
                    {
                        FeatureKey = key,
                        DetailHtml = $"<p><strong>{title}</strong></p><p>{description}</p><ul><li>تُفعَّل من لوحة مدير الشركة بعد طلب اشتراك وموافقة مدير النظام.</li><li>تظهر روابط الوحدة في القائمة الجانبية بعد التفعيل.</li></ul>",
                        PricingPolicyHtml = ServiceCatalogDocumentationHelper.BuildDefaultPricingPolicyHtml(title),
                        RenewalPolicyHtml = ServiceCatalogDocumentationHelper.BuildDefaultRenewalPolicyHtml(title),
                        UpdatedAt = DateTime.UtcNow
                    });
                }

                bool hasPricing = await db.FeaturePricings.AnyAsync(p =>
                    p.FeatureKey == key && p.BillingPeriod == PricingBillingPeriod.Monthly);
                if (!hasPricing)
                {
                    db.FeaturePricings.Add(new FeaturePricing
                    {
                        FeatureKey = key,
                        BillingPeriod = PricingBillingPeriod.Monthly,
                        ChargeUnit = PricingChargeUnit.PerNetwork,
                        AmountSYP = 0m,
                        AmountUSD = 0m,
                        Currency = PricingCurrency.SYP_New,
                        IsActive = true,
                        Notes = "Company business module (auto-seeded)",
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    });
                }
            }

            await db.SaveChangesAsync();

            List<int> companyNetworkIds = await db.Networks
                .AsNoTracking()
                .Where(n => n.ParentNetworkId == null)
                .Select(n => n.Id)
                .ToListAsync();

            DateTime now = DateTime.Now;
            foreach (int networkId in companyNetworkIds)
            {
                foreach ((string key, _, _) in modules)
                {
                    bool subscribed = await db.NetworkServiceSubscriptions.AnyAsync(s =>
                        s.NetworkId == networkId && s.FeatureKey == key);
                    if (subscribed)
                    {
                        continue;
                    }

                    db.NetworkServiceSubscriptions.Add(new NetworkServiceSubscription
                    {
                        NetworkId = networkId,
                        FeatureKey = key,
                        BillingPeriod = PricingBillingPeriod.Monthly,
                        StartAt = now,
                        ExpiresAt = BillingPeriodDateCalculator.AddPeriod(now, PricingBillingPeriod.Monthly),
                        Status = NetworkServiceSubscriptionStatus.Active,
                        CreatedAt = now,
                        UpdatedAt = now
                    });
                }
            }

            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر بذر وحدات إدارة الشركة.");
        }
    }

    private static async Task SeedAiAgentRolePricingAsync(ApplicationDbContext db, ILogger logger)
    {
        try
        {
            foreach (AiAgentFeatureCatalog.Definition def in AiAgentFeatureCatalog.All)
            {
                bool hasInfo = await db.FeaturePublicInfos.AnyAsync(f => f.FeatureKey == def.FeatureKey);
                if (!hasInfo)
                {
                    db.FeaturePublicInfos.Add(new FeaturePublicInfo
                    {
                        FeatureKey = def.FeatureKey,
                        DetailHtml =
                            $"<p><strong>{def.DisplayName}</strong></p><p>{def.Description}</p>" +
                            "<ul><li>يُطلب اشتراك من لوحة مدير الشركة ثم موافقة مدير النظام.</li>" +
                            "<li>بعد التفعيل يمكن تشغيل الدور من إعدادات خدمة العملاء / فريق AI.</li></ul>",
                        PricingPolicyHtml = ServiceCatalogDocumentationHelper.BuildDefaultPricingPolicyHtml(def.DisplayName),
                        RenewalPolicyHtml = ServiceCatalogDocumentationHelper.BuildDefaultRenewalPolicyHtml(def.DisplayName),
                        UpdatedAt = DateTime.UtcNow
                    });
                }

                bool hasPricing = await db.FeaturePricings.AnyAsync(p =>
                    p.FeatureKey == def.FeatureKey && p.BillingPeriod == PricingBillingPeriod.Monthly);
                if (!hasPricing)
                {
                    db.FeaturePricings.Add(new FeaturePricing
                    {
                        FeatureKey = def.FeatureKey,
                        BillingPeriod = PricingBillingPeriod.Monthly,
                        ChargeUnit = PricingChargeUnit.PerNetwork,
                        AmountSYP = 0m,
                        AmountUSD = 0m,
                        Currency = PricingCurrency.SYP_New,
                        IsActive = true,
                        Notes = "AI agent role (auto-seeded)",
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    });
                }
            }

            await db.SaveChangesAsync();

            List<int> companyNetworkIds = await db.Networks
                .AsNoTracking()
                .Where(n => n.ParentNetworkId == null)
                .Select(n => n.Id)
                .ToListAsync();

            DateTime now = DateTime.Now;
            foreach (int networkId in companyNetworkIds)
            {
                foreach (AiAgentFeatureCatalog.Definition def in AiAgentFeatureCatalog.All)
                {
                    bool subscribed = await db.NetworkServiceSubscriptions.AnyAsync(s =>
                        s.NetworkId == networkId && s.FeatureKey == def.FeatureKey);
                    if (subscribed)
                    {
                        continue;
                    }

                    db.NetworkServiceSubscriptions.Add(new NetworkServiceSubscription
                    {
                        NetworkId = networkId,
                        FeatureKey = def.FeatureKey,
                        BillingPeriod = PricingBillingPeriod.Monthly,
                        StartAt = now,
                        ExpiresAt = BillingPeriodDateCalculator.AddPeriod(now, PricingBillingPeriod.Monthly),
                        Status = NetworkServiceSubscriptionStatus.Active,
                        CreatedAt = now,
                        UpdatedAt = now
                    });
                }
            }

            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر بذر تسعير موظفي AI.");
        }
    }
}
