namespace RadaTik.Navigation;

/// <summary>كتالوج سايدبار بوابة العميل — نفس شكل CompanySidebarCatalog.</summary>
public static class ClientPortalSidebarCatalog
{
    public static IReadOnlyList<NavSectionDef> GetSections() =>
    [
        new NavSectionDef
        {
            Key = "do",
            Title = "ماذا تريد؟",
            IconClass = "fas fa-hand-pointer",
            CssClass = "nav-section-quick",
            StaticTitle = true,
            Flat = true,
            Entries =
            [
                Link("cp-home", "الرئيسية", "fas fa-home", "Index"),
                Link("cp-renew", "جدّد اشتراكي", "fas fa-sync-alt", "RenewSubscription"),
                Link("cp-topup", "أضف رصيداً", "fas fa-wallet", "RequestTopUp"),
                Link(
                    "cp-sham-cash",
                    "ادفع بشام كاش",
                    "fas fa-qrcode",
                    "SmartPay",
                    activeActions: ["SmartPay", "SmartPayDetails", "SmartPaySubmitProof"]),
                Link(
                    "cp-maintenance",
                    "الإنترنت لا يعمل",
                    "fas fa-wifi",
                    "CreateMaintenanceRequest",
                    activeActions: ["CreateMaintenanceRequest", "MaintenanceRequests", "MaintenanceRequestDetails"]),
                Link(
                    "cp-support-chat",
                    "الدعم المباشر",
                    "fas fa-comments",
                    "SupportChat",
                    activeActions: ["SupportChat", "SupportChatNew"]),
                Link(
                    "cp-plans",
                    "غيّر الباقة",
                    "fas fa-tachometer-alt",
                    "AvailablePlans",
                    activeActions: ["AvailablePlans", "SpeedChangeRequests"])
            ]
        },
        new NavSectionDef
        {
            Key = "account",
            Title = "حسابي",
            IconClass = "fas fa-user-circle",
            CssClass = "nav-section-account",
            StaticTitle = true,
            Flat = true,
            Entries =
            [
                new NavEntryDef
                {
                    Link = ClientLink(
                        "cp-notifications",
                        "التنبيهات",
                        "fas fa-bell",
                        "Notifications",
                        badgeDomId: "clientPortalUnreadNotificationsBadge")
                },
                new NavEntryDef { Link = ClientLink("cp-my-traffic", "سرعتي", "fas fa-chart-line", "MyTraffic") },
                new NavEntryDef
                {
                    Link = ClientLink("cp-maint-invoices", "فواتير الصيانة", "fas fa-file-invoice", "MaintenanceInvoices")
                },
                new NavEntryDef { Link = ClientLink("cp-my-profile", "بياناتي", "fas fa-user-edit", "MyProfile") }
            ]
        },
        new NavSectionDef
        {
            Key = "complaints",
            Title = null,
            CssClass = "nav-section-complaints",
            Flat = true,
            StaticTitle = true,
            Entries =
            [
                new NavEntryDef
                {
                    Link = ClientLink("cp-complaints", "الشكاوى", "fas fa-phone-volume", "Complaints"),
                    VisibleWhen = ctx => ctx.HasComplaintContacts
                }
            ]
        }
    ];

    private static NavEntryDef Link(
        string key,
        string title,
        string icon,
        string action,
        string[]? activeActions = null) =>
        new() { Link = ClientLink(key, title, icon, action, activeActions: activeActions) };

    private static NavLinkDef ClientLink(
        string key,
        string title,
        string icon,
        string action,
        string[]? activeActions = null,
        string? badgeDomId = null) =>
        new()
        {
            Key = key,
            Title = title,
            IconClass = icon,
            RouteName = "clientPortal-actions",
            RouteValues = new Dictionary<string, string?> { ["action"] = action },
            Area = "ClientPortal",
            Controller = "ClientPortal",
            Action = action,
            ActiveControllers = ["ClientPortal"],
            ActiveActions = activeActions ?? [action],
            BadgeDomId = badgeDomId
        };
}
