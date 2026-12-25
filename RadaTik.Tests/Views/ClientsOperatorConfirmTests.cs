using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ClientsOperatorConfirmTests
{
    [Fact]
    public void ShellAndLayout_IncludeStructuredConfirmAssets()
    {
        string shell = File.ReadAllText(Find("RadaTik", "Views", "Shared", "_Shell.cshtml"));
        string layout = File.ReadAllText(Find("RadaTik", "Views", "Shared", "_Layout.cshtml"));

        Assert.Contains("radatik-confirm.css", shell);
        Assert.Contains("radatik-confirm.js", shell);
        Assert.Contains("radatik-confirm.css", layout);
        Assert.Contains("radatik-confirm.js", layout);
    }

    [Fact]
    public void ConfirmScript_ShowsSubscriberAmountAndMikroTikBeforeSubmit()
    {
        string js = File.ReadAllText(Find("RadaTik", "wwwroot", "js", "radatik-confirm.js"));
        Assert.Contains("window.radatikConfirm", js);
        Assert.Contains("data-radatik-confirm", js);
        Assert.Contains("data-confirm-client", js);
        Assert.Contains("data-confirm-amount", js);
        Assert.Contains("data-confirm-mikrotik", js);
        Assert.Contains("data-radatik-confirm-cancel", js);
        Assert.Contains("cancelBtn.focus()", js);
        Assert.Contains("requestSubmit", js);
        Assert.DoesNotContain("btnOpenBulkDeleteSelected", js);
    }

    [Fact]
    public void KeyboardShortcuts_DoNotOpenBulkDelete()
    {
        string js = File.ReadAllText(Find("RadaTik", "wwwroot", "js", "keyboard-shortcuts.js"));
        Assert.DoesNotContain("btnOpenBulkDeleteSelected", js);
        Assert.DoesNotContain("key === 'delete'", js);
        Assert.DoesNotContain("key === 'del'", js);
        Assert.Contains("btnBulkFreezeSelected", js);
        Assert.Contains("btnBulkUnfreezeSelected", js);
    }

    [Fact]
    public void ClientsIndex_UsesStructuredConfirmForMoneyAndMikroTik()
    {
        string view = ClientsIndexViewSource.ReadAdminIndex();
        Assert.Contains("askClientsConfirm", view);
        Assert.Contains("clients-bulk-confirm-hint", view);
        Assert.Contains("الحذف يتم من الزر فقط", view);
        Assert.Contains("btnOpenBulkDeleteSelected", view);
        Assert.Contains("bulkDeleteConfirmInput", view);
        Assert.DoesNotContain("return confirm('هل تريد تجديد", view);
        Assert.DoesNotContain("onclick=\"return confirm('هل تريد التحقق من الحسابات المنتهية؟');\"", view);
        Assert.Contains("data-radatik-confirm", view);
    }

    [Fact]
    public void ClientsTableRows_ConfirmRenewSyncAndDelete()
    {
        string rows = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "_ClientsIndexTableRows.cshtml"));
        Assert.Contains("js-renew-form", rows);
        Assert.Contains("js-sync-form", rows);
        Assert.Contains("js-delete-form", rows);
        Assert.Contains("data-confirm-client", rows);
        Assert.Contains("data-confirm-mikrotik", rows);
        Assert.DoesNotContain("onsubmit=\"return confirm", rows);
    }

    [Fact]
    public void ClientMoneyPages_ReplaceNativeApproveConfirms()
    {
        string details = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "Details.cshtml"));
        string expired = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "ExpiredAccounts.cshtml"));
        string expiring = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "ExpiringIn3Days.cshtml"));
        string renew = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "RenewSubscription.cshtml"));
        string importAdmin = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "ImportFromServer.cshtml"));
        string importEmployee = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "ImportFromServer.cshtml"));
        string smartPay = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "SmartPayIntents", "Index.cshtml"));
        string topUp = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "ClientWalletTopUpRequests", "Index.cshtml"));
        string allUsers = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "MikroTikServers", "AllUsers.cshtml"));

        Assert.Contains("data-radatik-confirm", details);
        Assert.DoesNotContain("confirm(", details);
        Assert.Contains("data-radatik-confirm", expired);
        Assert.DoesNotContain("onclick=\"return confirm('تمديد", expired);
        Assert.Contains("data-radatik-confirm", expiring);
        Assert.DoesNotContain("onclick=\"return confirm('تمديد", expiring);
        Assert.Contains("data-radatik-confirm", renew);
        Assert.DoesNotContain("onclick=\"return confirm('هل أنت متأكد من تجديد", renew);
        Assert.Contains("askImportConfirm", importAdmin);
        Assert.Contains("askImportConfirm", importEmployee);
        Assert.Contains("data-radatik-confirm", smartPay);
        Assert.DoesNotContain("تأكيد اعتماد شحن المحفظة بالمبلغ المستلم", smartPay);
        Assert.Contains("data-radatik-confirm", topUp);
        Assert.DoesNotContain("onclick=\"return confirm('تأكيد رفض الطلب؟');\"", topUp);
        Assert.Contains("data-radatik-confirm", allUsers);
        Assert.Contains("confirmAllUsersImport", allUsers);
    }

    private static string Find(params string[] parts)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(new[] { dir }.Concat(parts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException(Path.Combine(parts));
    }
}
