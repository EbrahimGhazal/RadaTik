using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ClientsIndexColumnPickerTests
{
    [Fact]
    public void CompanyAdminClientsIndex_ReappliesDisplayAfterDataTablesVisibility()
    {
        string text = ClientsIndexViewSource.ReadAdminIndex();
        Assert.Contains("applyInlineColumnDisplay", text);
        Assert.Contains("columns.adjust().draw(false)", text);
        Assert.Contains("column-toggle", text);
    }

    [Fact]
    public void CompanyEmployeeClientsIndex_ReappliesDisplayAfterDataTablesVisibility()
    {
        string text = ClientsIndexViewSource.ReadAdminIndex();
        Assert.Contains("applyInlineColumnDisplay", text);
        Assert.Contains("columns.adjust().draw(false)", text);
        Assert.Contains("column-toggle", text);
        Assert.Contains("clients-table-counts", text);
        Assert.Contains("clientsVisibleCount", text);
        Assert.Contains("clients.admin.pageLength", text);
        Assert.Contains("CLIENTS_PAGE_LENGTH_DEFAULT = 50", text);
        Assert.Contains("readSavedClientsPageLength", text);
        Assert.Contains("length.dt", text);
        Assert.Contains("data-details-url", text);
        Assert.Contains("bindClientsRowDetailsNavigation", text);
        Assert.Contains("clientsMobileSearchInput", text);
        Assert.Contains("rowMatchesCardSearch", text);
        Assert.Contains("filter-btn--all", text);
        Assert.Contains("data-search=", text);
        Assert.Contains("ExpiringIn7Days", text);
        Assert.Contains("clients-index-cards.css", text);
    }

    [Fact]
    public void CompanyAdminClientsIndex_MobileSearchHidesRowsWithImportantClass()
    {
        string view = ClientsIndexViewSource.ReadAdminIndex();
        Assert.Contains("clientsMobileSearchInput", view);
        Assert.Contains("rowMatchesCardSearch", view);
        Assert.Contains("setClientRowCardVisible", view);
        Assert.Contains("is-card-hidden", view);
        Assert.Contains("normalizeClientSearchText", view);
        Assert.Contains("rowMatchesAllFilters(rowNode, currentFilter, currentServerId)", view);
        Assert.Contains("clients-bulk-actions", view);
        Assert.Contains("clients-page--declutter", view);
        Assert.Contains("clients-legacy-filters", view);
        Assert.Contains("clientsBulkActionsBar", view);
        Assert.Contains("clients.columns.visible.v4", view);
        Assert.Contains("isClientsOpsCompact", view);
        Assert.Contains("clients-ops-compact", view);
        Assert.Contains("opsColumnOverrides", view);
        Assert.Contains("client-ops-account", view);
        Assert.Contains("client-ops-sender", view);
        Assert.Contains("clients-stats-speed", view);
        Assert.Contains("clients-dot--vip", view);
        Assert.Contains("clients-days--", view);
        Assert.Contains("clients-dot--online", view);
        Assert.Contains("clients.columns.layout.v1", view);
        Assert.Contains("colReorder", view);
        Assert.Contains("clients-col-resize", view);
        Assert.Contains("btnResetClientsColumnLayout", view);
        Assert.Contains("clientsRowDensitySelect", view);
        Assert.Contains("clients.rows.density.v1", view);
        Assert.Contains("applyClientsRowDensity", view);
        Assert.Contains("clients-select-hit", view);
        Assert.Contains("clients-index-cards.css", view);
        Assert.Contains("clients.admin.pageLength", view);
        Assert.Contains("CLIENTS_PAGE_LENGTH_DEFAULT = 50", view);
        Assert.Contains("readSavedClientsPageLength", view);
        Assert.Contains("btnOpenBulkDeleteSelected", view);
        Assert.Contains("bulkDeleteSelectedModal", view);
        Assert.Contains("bulk-delete-modal", view);
        Assert.Contains("bulkDeleteConfirmInput", view);
        Assert.Contains("btnOpenBulkChangeProfile", view);
        Assert.Contains("btnBulkRenewSelected", view);
        Assert.Contains("تجديد اشتراك المحدد", view);
        Assert.Contains("BulkRenewSelectedJson", view);
        Assert.Contains("SubscriptionRemainingDisplay", view);
        Assert.Contains("clients-days--clock", view);
        Assert.Contains("ClientsRowSnapshotJson", view);
        Assert.Contains("softRefreshClientRows", view);
        Assert.Contains("finishBulkSoftOrReload", view);
        Assert.Contains("patchClientRowFromSnapshot", view);
        Assert.Contains("btnBulkFreezeSelected", view);
        Assert.Contains("btnBulkUnfreezeSelected", view);
        Assert.Contains("BulkFreezeSelectedJson", view);
        Assert.Contains("BulkUnfreezeSelectedJson", view);
        Assert.Contains("actionServersModal", view);
        Assert.Contains("data-presence-servers", view);
        Assert.Contains("askActionServerMatrix", view);
        Assert.Contains("selectionJson", view);
        Assert.Contains("action-srv-cell", view);
        Assert.Contains("bulkChangeProfileModal", view);
        Assert.Contains("BulkChangeProfileJson", view);
        Assert.Contains("bulkChangeProfileSelect", view);
        Assert.Contains("no-select2", view);
        Assert.Contains("syncBulkChangeProfileConfirmButton", view);
        Assert.Contains("data-server-id", view);
        Assert.Contains("clients-table-counts", view);
        Assert.Contains("clientsVisibleCount", view);
        Assert.Contains("clientsSelectedCountChip", view);
        Assert.Contains("للتأكيد اكتب كلمة", view);
        Assert.Contains("BulkDeleteSelectedJson", view);
        Assert.Contains("التنفيذ على دفعات", view);
        Assert.Contains("انتهت مهلة Cloudflare", view);
        Assert.Contains("resolveBulkServerSelection", view);
        Assert.Contains("buildPerClientServerSelection", view);
        Assert.Contains("buildServerSubscriberGroups", view);
        Assert.Contains("تحديد السيرفر والمشتركين", view);
        Assert.Contains("action-servers-by-server", view);
        Assert.Contains("action-srv-conn-dot", view);
        Assert.Contains("isClientConnectedOnServer", view);
        Assert.Contains("connectedByClient", view);
        Assert.Contains("data-connected-servers", view);
        Assert.Contains("action-srv-group-online", view);
        Assert.Contains("presenceTrimmedCount", view);
        Assert.Contains("selectionJson", view);
        Assert.Contains("action-servers-matrix", view);
        Assert.Contains("data-details-url", view);
        Assert.Contains("bindClientsRowDetailsNavigation", view);
        Assert.Contains(".clients-select-cell, .clients-actions-cell, .action-buttons", view);
    }

    [Fact]
    public void ClientsIndexCardsCss_HidesFilteredRowsAndKeepsCheckboxBesideName()
    {
        string css = File.ReadAllText(FindView("wwwroot", "css", "clients-index-cards.css"));
        Assert.Contains("tr.client-row.is-card-hidden", css);
        Assert.Contains("display: none !important", css);
        Assert.Contains("td.clients-select-cell", css);
        Assert.Contains("grid-template-columns: minmax(0, 1fr) 2.5rem", css);
        Assert.Contains("action-servers-group__list", css);
        Assert.Contains("action-srv-conn-dot", css);
        Assert.Contains("clients-bulk-actions", css);
        Assert.Contains("clients-page--declutter", css);
        Assert.Contains("clients-legacy-filters", css);
        Assert.Contains("clients-stats-speed", css);
        Assert.Contains("clients-dot--vip", css);
        Assert.Contains("clients-days--success", css);
        Assert.DoesNotContain("content: \"تحديد\";", css);
        Assert.DoesNotContain("position: absolute !important", css);
        Assert.Contains("tr.client-row[data-details-url]", css);
        Assert.Contains("cursor: pointer", css);
        Assert.Contains("clients-ops-compact", css);
        Assert.Contains("client-ops-account", css);
        Assert.Contains("client-ops-sender", css);
    }

    [Fact]
    public void EmbeddedClientsCardsCss_DoesNotOverlayCheckboxOnName()
    {
        string css = File.ReadAllText(FindView("wwwroot", "css", "radtk-embedded-pages.css"));
        Assert.Contains("tr.client-row.is-card-hidden", css);
        Assert.Contains("display: none !important", css);
        Assert.Contains("td.clients-select-cell", css);
        Assert.DoesNotContain("content: \"تحديد\";", css);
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

        throw new FileNotFoundException("لم يتم العثور على عرض قائمة المشتركين: " + Path.Combine(relativeParts));
    }
}
