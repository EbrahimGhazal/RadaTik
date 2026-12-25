namespace RadaTik.Navigation;

/// <summary>كتالوج سايدبار مدير النظام — نفس شكل CompanySidebarCatalog.</summary>
public static class SystemAdminSidebarCatalog
{
    public static IReadOnlyList<NavSectionDef> GetSections() =>
    [
        new NavSectionDef
        {
            Key = "quick-access",
            Title = "وصول سريع",
            IconClass = "fas fa-bolt",
            CssClass = "nav-section-quick",
            StaticTitle = true,
            Flat = true,
            Entries =
            [
                new NavEntryDef
                {
                    Link = new NavLinkDef
                    {
                        Key = "sys-dashboard",
                        Title = "لوحة التحكم",
                        IconClass = "fas fa-gauge-high",
                        RouteName = "systemAdmin-actions",
                        RouteValues = new Dictionary<string, string?>
                        {
                            ["action"] = "Index",
                            ["tab"] = "dashboard"
                        },
                        Area = "SystemAdmin",
                        Controller = "SystemAdmin",
                        Action = "Index",
                        ActiveControllers = ["SystemAdmin"],
                        ActiveActions = ["Index"],
                        ActiveQueryType = "dashboard"
                    }
                },
                new NavEntryDef
                {
                    Link = new NavLinkDef
                    {
                        Key = "sys-join-requests",
                        Title = "طلبات الانضمام",
                        IconClass = "fas fa-user-plus",
                        RouteName = "systemAdmin-joinRequests",
                        Area = "SystemAdmin",
                        Controller = "JoinRequests",
                        Action = "Index",
                        ActiveControllers = ["JoinRequests"],
                        BadgeDomId = "sysJoinRequestsBadge",
                        UseJoinRequestsBadge = true
                    }
                }
            ]
        },
        new NavSectionDef
        {
            Key = "operations",
            Title = "الطلبات والعمليات",
            IconClass = "fas fa-inbox",
            ExpandControllers = ["ServiceRequests", "PasswordResetRequests", "SystemAdmin"],
            Entries =
            [
                new NavEntryDef
                {
                    IsDropdown = true,
                    DropdownTitle = "طلبات قيد المعالجة",
                    DropdownIcon = "fas fa-clipboard-list",
                    DropdownOpenControllers = ["ServiceRequests", "PasswordResetRequests", "SystemAdmin"],
                    Children =
                    [
                        new NavLinkDef
                        {
                            Key = "label:ops",
                            Title = "انضمام · خدمات · صيانة",
                            IconClass = ""
                        },
                        new NavLinkDef
                        {
                            Key = "sys-service-requests",
                            Title = "طلبات خدمات الشركات",
                            IconClass = "fas fa-file-contract",
                            RouteName = "systemAdmin-serviceRequests",
                            Area = "SystemAdmin",
                            Controller = "ServiceRequests",
                            Action = "Index",
                            ActiveControllers = ["ServiceRequests"],
                            BadgeDomId = "sysServiceRequestsBadge"
                        },
                        new NavLinkDef
                        {
                            Key = "sys-password-reset",
                            Title = "إعادة كلمة المرور",
                            IconClass = "fas fa-key",
                            RouteName = "systemAdmin-passwordResetRequests",
                            Area = "SystemAdmin",
                            Controller = "PasswordResetRequests",
                            Action = "Index",
                            ActiveControllers = ["PasswordResetRequests"],
                            BadgeDomId = "sysPasswordResetRequestsBadge"
                        },
                        new NavLinkDef
                        {
                            Key = "sys-maintenance",
                            Title = "طلبات الصيانة",
                            IconClass = "fas fa-wrench",
                            RouteName = "systemAdmin-actions",
                            RouteValues = new Dictionary<string, string?>
                            {
                                ["action"] = "Index",
                                ["tab"] = "maintenance"
                            },
                            Area = "SystemAdmin",
                            Controller = "SystemAdmin",
                            Action = "Index",
                            ActiveControllers = ["SystemAdmin"],
                            ActiveActions = ["Index"],
                            ActiveQueryType = "maintenance"
                        }
                    ]
                }
            ]
        },
        new NavSectionDef
        {
            Key = "entities",
            Title = "الكيانات",
            IconClass = "fas fa-building",
            ExpandControllers = ["Network", "SystemAdmin"],
            Entries =
            [
                new NavEntryDef
                {
                    IsDropdown = true,
                    DropdownTitle = "الشركات والشبكات",
                    DropdownIcon = "fas fa-network-wired",
                    DropdownOpenControllers = ["Network", "SystemAdmin"],
                    Children =
                    [
                        new NavLinkDef
                        {
                            Key = "label:entities",
                            Title = "شبكات · نقاط تحصيل",
                            IconClass = ""
                        },
                        new NavLinkDef
                        {
                            Key = "sys-networks-admins",
                            Title = "إدارة شبكات الشركات",
                            IconClass = "fas fa-sitemap",
                            RouteName = "systemAdmin-actions",
                            RouteValues = new Dictionary<string, string?>
                            {
                                ["action"] = "NetworksAndAdmins"
                            },
                            Area = "SystemAdmin",
                            Controller = "SystemAdmin",
                            Action = "NetworksAndAdmins",
                            ActiveControllers = ["SystemAdmin"],
                            ActiveActions = ["NetworksAndAdmins"]
                        },
                        new NavLinkDef
                        {
                            Key = "sys-collection-points",
                            Title = "نقاط التحصيل",
                            IconClass = "fas fa-map-marker-alt",
                            RouteName = "systemAdmin-actions",
                            RouteValues = new Dictionary<string, string?>
                            {
                                ["action"] = "Index",
                                ["tab"] = "collectionpoints"
                            },
                            Area = "SystemAdmin",
                            Controller = "SystemAdmin",
                            Action = "Index",
                            ActiveControllers = ["SystemAdmin"],
                            ActiveActions = ["Index"],
                            ActiveQueryType = "collectionpoints"
                        }
                    ]
                }
            ]
        },
        new NavSectionDef
        {
            Key = "finance",
            Title = "المالية",
            IconClass = "fas fa-coins",
            ExpandControllers = ["FundingRequests", "Receipts", "CashBox", "PaymentMethods"],
            Entries =
            [
                new NavEntryDef
                {
                    IsDropdown = true,
                    DropdownTitle = "المدفوعات والقبض",
                    DropdownIcon = "fas fa-wallet",
                    DropdownOpenControllers = ["FundingRequests", "Receipts", "CashBox", "PaymentMethods"],
                    Children =
                    [
                        new NavLinkDef
                        {
                            Key = "label:finance",
                            Title = "تغذية · قبض · صندوق",
                            IconClass = ""
                        },
                        new NavLinkDef
                        {
                            Key = "sys-funding",
                            Title = "طلبات تغذية الرصيد",
                            IconClass = "fas fa-plus-circle",
                            RouteName = "systemAdmin-fundingRequests",
                            Area = "SystemAdmin",
                            Controller = "FundingRequests",
                            Action = "Index",
                            ActiveControllers = ["FundingRequests"],
                            BadgeDomId = "sysFundingRequestsBadge"
                        },
                        new NavLinkDef
                        {
                            Key = "sys-receipts",
                            Title = "سجل القبض المركزي",
                            IconClass = "fas fa-receipt",
                            RouteName = "systemAdmin-receipts",
                            Area = "SystemAdmin",
                            Controller = "Receipts",
                            Action = "Index",
                            ActiveControllers = ["Receipts"]
                        },
                        new NavLinkDef
                        {
                            Key = "sys-cashbox",
                            Title = "الصندوق النقدي",
                            IconClass = "fas fa-money-bill-wave",
                            RouteName = "systemAdmin-cashbox",
                            Area = "SystemAdmin",
                            Controller = "CashBox",
                            Action = "Index",
                            ActiveControllers = ["CashBox"]
                        },
                        new NavLinkDef
                        {
                            Key = "sys-payment-methods",
                            Title = "طرق الدفع",
                            IconClass = "fas fa-money-check-alt",
                            RouteName = "systemAdmin-paymentMethods",
                            Area = "SystemAdmin",
                            Controller = "PaymentMethods",
                            Action = "Index",
                            ActiveControllers = ["PaymentMethods"]
                        }
                    ]
                }
            ]
        },
        new NavSectionDef
        {
            Key = "services",
            Title = "الخدمات",
            IconClass = "fas fa-tags",
            Flat = true,
            ExpandControllers = ["ServiceCatalog"],
            Entries =
            [
                new NavEntryDef
                {
                    Link = new NavLinkDef
                    {
                        Key = "sys-service-catalog",
                        Title = "كتالوج الخدمات والتسعير",
                        IconClass = "fas fa-layer-group",
                        RouteName = "systemAdmin-serviceCatalog",
                        Area = "SystemAdmin",
                        Controller = "ServiceCatalog",
                        Action = "Index",
                        ActiveControllers = ["ServiceCatalog"]
                    }
                }
            ]
        },
        new NavSectionDef
        {
            Key = "account",
            Title = "حسابي",
            IconClass = "fas fa-user-cog",
            CssClass = "nav-section-account",
            Flat = true,
            ExpandControllers = ["Account"],
            Entries =
            [
                new NavEntryDef
                {
                    Link = new NavLinkDef
                    {
                        Key = "sys-account-profile",
                        Title = "إعدادات الحساب",
                        IconClass = "fas fa-user-circle",
                        RouteName = "systemAdmin-account-profile",
                        Area = "SystemAdmin",
                        Controller = "Account",
                        Action = "Profile",
                        ActiveControllers = ["Account"],
                        ActiveActions = ["Profile"]
                    }
                }
            ]
        }
    ];
}
