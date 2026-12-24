using Xunit;

namespace RadaTik.Tests.Views;

public sealed class CompanyAdminDashboardCardLinksTests
{
    [Fact]
    public void DashboardIndex_LinksKpiAndSubscriptionCardsWithFilters()
    {
        string view = File.ReadAllText(FindView("Areas", "CompanyAdmin", "Views", "Dashboard", "Index.cshtml"));

        Assert.Contains("asp-route=\"networkManager-clients\"", view);
        Assert.Contains("asp-route-action=\"ExpiredAccounts\"", view);
        Assert.Contains("asp-route-action=\"ExpiringIn7Days\"", view);
        Assert.Contains("asp-route-status=\"newThisMonth\"", view);
        int nowLayerAt = view.IndexOf("id=\"nm-layer-now\"", StringComparison.Ordinal);
        int analysisLayerAt = view.IndexOf("id=\"nm-layer-analysis\"", StringComparison.Ordinal);
        int newThisMonthAt = view.IndexOf("asp-route-status=\"newThisMonth\"", StringComparison.Ordinal);
        int newSubscriberAt = view.IndexOf("مشترك جديد", StringComparison.Ordinal);
        Assert.True(nowLayerAt >= 0 && analysisLayerAt > nowLayerAt && newThisMonthAt > analysisLayerAt);
        Assert.True(newSubscriberAt > nowLayerAt && newSubscriberAt < analysisLayerAt);
        Assert.DoesNotContain("id=\"nm-layer-today\"", view);
        Assert.DoesNotContain("href=\"#nm-layer-today\"", view);
        Assert.Contains("nm-now-actions", view);
        Assert.Contains("طلبات معلّقة", view);
        Assert.Contains("networkManager-requestsManagement", view);
        Assert.Contains("networkManager-employee-approvals", view);
        Assert.Contains("networkManager-renewalRequests", view);
        Assert.Contains("networkManager-client-wallet-topups", view);
        Assert.Contains("PendingRequests", view);
        Assert.Contains("is-view-list", view);
        Assert.Contains("data-active-view=\"list\"", view);
        Assert.Contains("radatik.nm.planViewMode.v2", view);
        Assert.Contains("طرق عرض أخرى", view);
        Assert.Contains("data-recent-more", view);
        Assert.Contains("عرض بقية العملاء", view);
        Assert.Contains("asp-route=\"networkManager-mikrotikservers\"", view);
        Assert.Contains("asp-route=\"networkManager-sector\"", view);
        Assert.Contains("asp-route=\"networkManager-receiver\"", view);
        Assert.Contains("nm-kpi-card--link", view);
        Assert.Contains("nm-sub-pill--link", view);
        Assert.Contains("nm-live-conn", view);
        Assert.Contains("nm-dashboard-org.css", view);
        string orgCss = File.ReadAllText(FindView("wwwroot", "css", "nm-dashboard-org.css"));
        Assert.Contains(".nm-dashboard-v2 .operational-sys-hero--dashboard", orgCss);
        Assert.Contains("@media (min-width: 1200px)", orgCss);
        Assert.DoesNotContain("body:has(.nm-dashboard-v2) .header-page-title", orgCss);
        Assert.DoesNotContain(".sys-hero-title {\n        position: absolute;", orgCss);
        Assert.Contains("nm-layer-now", view);
        Assert.Contains("ما يحتاج تدخلاً الآن", view);
        Assert.Contains("أكثر الباقات استخداماً", view);
        Assert.DoesNotContain("الباقات والعملاء الجدد", view);
        Assert.Contains("asp-route-status=\"overdueInstallation\"", view);
        Assert.Contains("asp-route-queue=\"unassigned\"", view);
        Assert.Contains("asp-route-queue=\"overdue\"", view);
        string maintenanceView = File.ReadAllText(FindView("Areas", "CompanyAdmin", "Views", "RequestsManagement", "MaintenanceRequests.cshtml"));
        Assert.Contains("queue = \"unassigned\"", maintenanceView);
        Assert.Contains("queue = \"overdue\"", maintenanceView);
        string requestsController = File.ReadAllText(FindView("Controllers", "RequestsManagementController.cs"));
        Assert.Contains("MaintenanceQueueRules.ForNetwork", requestsController);
        Assert.Contains("ScopeMaintenance", requestsController);
        Assert.Contains("غير مسندة", maintenanceView);
        Assert.Contains("متأخرة", maintenanceView);
        string orgCssNow = File.ReadAllText(FindView("wwwroot", "css", "nm-dashboard-org.css"));
        Assert.Contains(".nm-now-strip .nm-now-card", orgCssNow);
        Assert.Contains("flex: 1 1 9.5rem", orgCssNow);
        Assert.Contains("flex: 1 1 calc(25% - 0.6rem)", orgCssNow);
        Assert.Contains("nmLiveDetailsFold", view);
        Assert.Contains("عرض مدة الانقطاع وتحديث السيرفرات", view);
        Assert.Contains("nmNowDisconnected", view);
        Assert.Contains("nmLiveChartsFold", view);
        Assert.Contains("nmGrowthChartsFold", view);
        Assert.Contains("عرض مخططات الإضافات اليومية", view);
        Assert.Contains("nm-analysis-plans", view);
        Assert.Contains("nm-recent-clients-card", view);
        Assert.Contains("data-plans-more", view);
        Assert.Contains("عرض كل الباقات", view);
        Assert.Contains("nmMapFold", view);
        Assert.Contains("عرض خريطة الأبراج واللواقط", view);
        Assert.Contains("مركز العمليات", view);
        Assert.Contains("مشترك جديد", view);
        Assert.DoesNotContain("networkManager-wallet-index", view);
        Assert.DoesNotContain("id=\"nmLiveKpiConnected\"", view);
        Assert.DoesNotContain("id=\"nmLiveKpiDisconnected\"", view);
        int plansAt = view.IndexOf("أكثر الباقات استخداماً", StringComparison.Ordinal);
        int mapAt = view.IndexOf("عرض خريطة الأبراج واللواقط", StringComparison.Ordinal);
        int growthAt = view.IndexOf("عرض مخططات الإضافات اليومية", StringComparison.Ordinal);
        Assert.True(plansAt >= 0 && mapAt > plansAt && growthAt > mapAt);
        Assert.Contains("عرض مخططات الاتصال", view);
        Assert.Contains("LiveConnectionInsights", view);
        Assert.Contains("nmChartLiveDonut", view);
        Assert.Contains("nmChartLiveServers", view);
        Assert.Contains("openClientsFilter", view);
        Assert.Contains("serverId", view);
        Assert.Contains("dashboard-live-connection.css", view);
        Assert.Contains("data-live-filter=\"inactive\"", view);
        Assert.Contains("liveStatusByDonutIndex", view);
        Assert.Contains("nmLiveKpiInactive", view);
        Assert.Contains("nmLiveServerList", view);
        Assert.Contains("RefreshServerLiveConnection", view);
        Assert.Contains("data-server-refresh", view);
        Assert.Contains("serverRefreshTooltip", view);
        Assert.Contains("nm-live-server-chip__btn", view);
        Assert.Contains("onClick", view);
        Assert.Contains("35.52, 35.78", view);
        Assert.Contains("nmReceiverTooltipHtml", view);
        Assert.Contains("nm-flow__node", view);
        Assert.Contains("nm-flow__bar", view);
        Assert.Contains("data-plan-sort=\"share\"", view);
        Assert.Contains("data-plan-sort=\"speed\"", view);
        Assert.Contains("حسب النسب", view);
        Assert.Contains("حسب السرعة", view);
        Assert.Contains("nmPlanDetail", view);
        Assert.Contains("أكثر الباقات استخداماً", view);
        Assert.Contains("مجموع السرعات", view);
        Assert.Contains("nm-flow__summary", view);
        Assert.Contains("nm-flow__chip--speed", view);
        Assert.Contains("data-plan-view-mode=\"list\"", view);
        Assert.Contains("data-plan-view-mode=\"orbit\"", view);
        Assert.Contains("data-plan-view-mode=\"chart\"", view);
        Assert.Contains("nm-flow__glance", view);
        Assert.Contains("nm-flow__chart-center", view);
        Assert.Contains("nmPlanDoughnut", view);
        Assert.Contains("data-consume", view);
        Assert.Contains("nm-flow__bar-fill", view);
        Assert.DoesNotContain("basemaps.cartocdn.com", view);
        Assert.Contains("tile.openstreetmap.org", view);
        Assert.Contains("لاقط", view);
    }

    [Fact]
    public void ClientsIndex_AppliesStatusQueryFilterIncludingNewThisMonth()
    {
        string view = ClientsIndexViewSource.ReadAdminIndex();
        string state = File.ReadAllText(FindView("Services", "Clients", "ClientsIndexViewState.cs"));

        Assert.Contains("Query[\"status\"]", state);
        Assert.Contains("Query[\"serverId\"]", state);
        Assert.Contains("Query[\"receiverId\"]", state);
        Assert.Contains("rowMatchesServerFilter", view);
        Assert.Contains("rowMatchesReceiverFilter", view);
        Assert.Contains("data-serving-server-id", view);
        Assert.Contains("newThisMonth", view);
        Assert.Contains("data-new-this-month", view);
        Assert.Contains("case 'newThisMonth':", view);
        Assert.Contains("overdueinstallation", state);
        Assert.Contains("data-overdue-installation", view);
        Assert.Contains("case 'overdueInstallation':", view);
        Assert.Contains("ExpiringIn7Days", view);
    }

    [Fact]
    public void ExpiringIn7DaysView_ExistsForCompanyAdmin()
    {
        string view = File.ReadAllText(FindView("Areas", "CompanyAdmin", "Views", "Clients", "ExpiringIn7Days.cshtml"));
        Assert.Contains("اشتراكات تنتهي خلال 7 أيام", view);
        Assert.Contains("خلال 4–7 أيام", view);
    }

    private static string FindView(params string[] relativeParts)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(new[] { dir, "RadaTik" }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException("لم يتم العثور على العرض: " + Path.Combine(relativeParts));
    }
}
