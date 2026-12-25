namespace RadaTik.Navigation;

/// <summary>كتالوج سايدبار نقطة التحصيل — نفس شكل CompanySidebarCatalog.</summary>
public static class CollectionPointSidebarCatalog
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
                        Key = "cp-dashboard",
                        Title = "لوحة التحصيل",
                        IconClass = "fas fa-cash-register",
                        RouteName = "collectionPoint-actions",
                        RouteValues = new Dictionary<string, string?> { ["action"] = "Index" },
                        Area = "CollectionPoint",
                        Controller = "CollectionPoint",
                        Action = "Index",
                        ActiveControllers = ["CollectionPoint"],
                        ActiveActions = ["Index"],
                        Featured = true,
                        ExtraCssClass = "nav-link-featured"
                    }
                },
                new NavEntryDef
                {
                    Link = new NavLinkDef
                    {
                        Key = "cp-history",
                        Title = "سجل التحصيل",
                        IconClass = "fas fa-history",
                        RouteName = "collectionPoint-actions",
                        RouteValues = new Dictionary<string, string?> { ["action"] = "History" },
                        Area = "CollectionPoint",
                        Controller = "CollectionPoint",
                        Action = "History",
                        ActiveControllers = ["CollectionPoint"],
                        ActiveActions = ["History"]
                    }
                }
            ]
        },
        new NavSectionDef
        {
            Key = "finance",
            Title = "المالية",
            IconClass = "fas fa-coins",
            ExpandControllers = ["Wallet", "CashBox", "Receipts", "CollectionPoint"],
            Entries =
            [
                new NavEntryDef
                {
                    IsDropdown = true,
                    DropdownTitle = "المحفظة",
                    DropdownIcon = "fas fa-wallet",
                    DropdownOpenControllers = ["Wallet"],
                    Children =
                    [
                        new NavLinkDef
                        {
                            Key = "label:wallet",
                            Title = "رصيد نقطة التحصيل",
                            IconClass = ""
                        },
                        new NavLinkDef
                        {
                            Key = "cp-wallet-topup",
                            Title = "طلب تغذية رصيد",
                            IconClass = "fas fa-plus-circle",
                            RouteName = "collectionPoint-wallet-topup",
                            Area = "CollectionPoint",
                            Controller = "Wallet",
                            Action = "TopUp",
                            ActiveControllers = ["Wallet"],
                            ActiveActions = ["TopUp"]
                        },
                        new NavLinkDef
                        {
                            Key = "cp-wallet-client-topups",
                            Title = "طلبات تغذية المشتركين",
                            IconClass = "fas fa-user-check",
                            RouteName = "collectionPoint-wallet-client-topups",
                            Area = "CollectionPoint",
                            Controller = "Wallet",
                            Action = "ClientTopUpRequests",
                            ActiveControllers = ["Wallet"],
                            ActiveActions = ["ClientTopUpRequests"]
                        },
                        new NavLinkDef
                        {
                            Key = "cp-wallet-smart-pay",
                            Title = "شام كاش",
                            IconClass = "fas fa-qrcode",
                            RouteName = "collectionPoint-sham-cash",
                            Area = "CollectionPoint",
                            Controller = "Wallet",
                            Action = "SmartPayIntents",
                            ActiveControllers = ["Wallet"],
                            ActiveActions = ["SmartPayIntents", "ApproveSmartPay", "RejectSmartPay"]
                        }
                    ]
                },
                new NavEntryDef
                {
                    IsDropdown = true,
                    DropdownTitle = "النقد والقبض",
                    DropdownIcon = "fas fa-money-bill-wave",
                    DropdownOpenControllers = ["CashBox", "Receipts", "CollectionPoint"],
                    Children =
                    [
                        new NavLinkDef
                        {
                            Key = "label:cash",
                            Title = "نقد باليد",
                            IconClass = ""
                        },
                        new NavLinkDef
                        {
                            Key = "cp-cashbox",
                            Title = "الصندوق النقدي",
                            IconClass = "fas fa-cash-register",
                            Area = "CollectionPoint",
                            Controller = "CashBox",
                            Action = "Index",
                            ActiveControllers = ["CashBox"]
                        },
                        new NavLinkDef
                        {
                            Key = "cp-receipts",
                            Title = "سجل القبض",
                            IconClass = "fas fa-receipt",
                            RouteName = "collectionPoint-receipts",
                            Area = "CollectionPoint",
                            Controller = "Receipts",
                            Action = "Index",
                            ActiveControllers = ["Receipts"]
                        }
                    ]
                }
            ]
        }
    ];
}
