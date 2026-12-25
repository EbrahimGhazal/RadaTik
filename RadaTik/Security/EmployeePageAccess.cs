using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Filters;
using RadaTik.Services;

namespace RadaTik.Security;

/// <summary>
/// يوسّع دخول مدير الشركة ليشمل الموظف، ويترك القرار لصلاحية الصفحة.
/// </summary>
public sealed class EmployeeCompanyAdminAccessConvention : IApplicationModelConvention
{
    public void Apply(ApplicationModel application)
    {
        foreach (ControllerModel controller in application.Controllers)
        {
            string? ns = controller.ControllerType.Namespace;
            if (ns == null || !ns.Contains(".Areas.CompanyAdmin", StringComparison.Ordinal))
            {
                continue;
            }

            Widen(controller.Attributes);
            foreach (ActionModel action in controller.Actions)
            {
                Widen(action.Attributes);
            }
        }
    }

    private static void Widen(IReadOnlyList<object> attributes)
    {
        foreach (object attribute in attributes)
        {
            if (attribute is not AuthorizeAttribute auth || string.IsNullOrWhiteSpace(auth.Roles))
            {
                continue;
            }

            if (!auth.Roles.Contains(RoleNames.NetworkAdministrator, StringComparison.Ordinal))
            {
                continue;
            }

            if (auth.Roles.Contains(RoleNames.CompanyEmployee, StringComparison.Ordinal))
            {
                continue;
            }

            auth.Roles = auth.Roles + "," + RoleNames.CompanyEmployee + "," + RoleNames.EmployeeLegacy;
        }
    }
}

public enum EmployeePageAccessKind
{
    Require,
    Allow
}

public readonly record struct EmployeePageRequirement(EmployeePageAccessKind Kind, string[] AnyOf)
{
    public static EmployeePageRequirement Allow() => new(EmployeePageAccessKind.Allow, []);

    public static EmployeePageRequirement Require(params string[] keys) =>
        new(EmployeePageAccessKind.Require, keys);
}

/// <summary>
/// يمنع الموظف من صفحات مدير الشركة إلا إذا مُنحت له صلاحية الصفحة.
/// </summary>
public sealed class EmployeeGrantedPageFilter(IPermissionService permissions) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        System.Security.Claims.ClaimsPrincipal user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            return;
        }

        if (user.IsInRole(RoleNames.SystemAdministrator) || user.IsInRole(RoleNames.NetworkAdministrator))
        {
            return;
        }

        if (!user.IsInRole(RoleNames.CompanyEmployee) && !user.IsInRole(RoleNames.EmployeeLegacy))
        {
            return;
        }

        string area = context.RouteData.Values["area"]?.ToString() ?? "";
        string controller = context.RouteData.Values["controller"]?.ToString() ?? "";
        string action = context.RouteData.Values["action"]?.ToString() ?? "";
        bool companyAdmin = area.Equals("CompanyAdmin", StringComparison.OrdinalIgnoreCase);
        bool companyEmployee = area.Equals("CompanyEmployee", StringComparison.OrdinalIgnoreCase);
        if (!companyAdmin && !companyEmployee)
        {
            return;
        }

        string? listType = context.RouteData.Values["type"]?.ToString();
        if (string.IsNullOrWhiteSpace(listType))
        {
            listType = context.HttpContext.Request.Query["type"];
        }

        if (!EmployeePageAccessCatalog.TryResolve(
                controller,
                action,
                context.HttpContext.Request.Method,
                listType,
                out EmployeePageRequirement requirement))
        {
            if (companyEmployee && IsEmployeeSelfServiceController(controller))
            {
                return;
            }

            context.Result = new ForbidResult();
            return;
        }

        if (requirement.Kind == EmployeePageAccessKind.Allow)
        {
            return;
        }

        if (requirement.AnyOf.Length == 0)
        {
            context.Result = new ForbidResult();
            return;
        }

        foreach (string key in requirement.AnyOf)
        {
            if (await permissions.HasPermissionAsync(user, key))
            {
                return;
            }
        }

        context.Result = new ForbidResult();
    }

    private static bool IsEmployeeSelfServiceController(string controller) =>
        controller.Equals("Account", StringComparison.OrdinalIgnoreCase)
        || controller.Equals("MyPayroll", StringComparison.OrdinalIgnoreCase)
        || controller.Equals("MyEmployeeTasks", StringComparison.OrdinalIgnoreCase);
}

public static class EmployeePageAccessCatalog
{
    private sealed record PageSpec(
        string View,
        string? Create = null,
        string? Edit = null,
        string? Delete = null,
        string? Manage = null,
        string? Uniform = null);

    private static readonly Dictionary<string, PageSpec> Pages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Dashboard"] = new("CompanyDashboard.View"),
        ["Network"] = new("Network.View", Manage: "Network.Manage"),
        ["Profile"] = new("Profiles.View", Manage: "Profiles.Manage"),
        ["PriceOffers"] = new("PriceOffers.View", Manage: "PriceOffers.Manage"),
        ["MikroTikServers"] = new("MikroTikServers.View", "MikroTikServers.Create", "MikroTikServers.Edit", "MikroTikServers.Delete"),
        ["MikroTikTraffic"] = new("MikroTikTraffic.View"),
        ["MikroTikProgramming"] = new("MikroTikProgramming.View", "MikroTikProgramming.Generate", Manage: "MikroTikProgramming.Manage"),
        ["Sector"] = new("Sectors.View", "Sectors.Create", "Sectors.Edit", "Sectors.Delete"),
        ["Receiver"] = new("Receivers.View", "Receivers.Create", "Receivers.Edit", "Receivers.Delete"),
        ["AntennaCalibration"] = new("AntennaCalibration.View", Uniform: "AntennaCalibration.View"),
        ["Clients"] = new("Clients.View", "Clients.Create", "Clients.Edit", "Clients.Delete"),
        ["NewSubscriberWizard"] = new("Clients.Create", Uniform: "Clients.Create"),
        ["PrivateSubscriberSetup"] = new("Clients.Create", Uniform: "Clients.Create"),
        ["SubscriberInstallationInvoices"] = new("InstallationInvoices.View", Manage: "InstallationInvoices.Manage"),
        ["SubscriberInstallationPricing"] = new("InstallationPricing.View", Manage: "InstallationPricing.Manage"),
        ["ClientPresence"] = new("ClientPresence.View", Manage: "ClientPresence.Manage"),
        ["RequestsManagement"] = new("Requests.View"),
        ["MaintenanceInvoices"] = new("MaintenanceInvoices.View"),
        ["MaintenancePricing"] = new("MaintenancePricing.View", Manage: "MaintenancePricing.Manage"),
        ["JoinRequests"] = new("PasswordResets.View", Manage: "PasswordResets.Manage"),
        ["EmployeeServiceApprovals"] = new("EmployeeApprovals.View", Manage: "EmployeeApprovals.Manage"),
        ["CustomerService"] = new("CustomerService.Inbox"),
        ["Warehouse"] = new("Warehouse.View", Manage: "Warehouse.Manage"),
        ["WarehouseStocktake"] = new("WarehouseStocktake.Manage", Uniform: "WarehouseStocktake.Manage"),
        ["MaterialPurchaseInvoices"] = new("MaterialPurchase.View", Manage: "MaterialPurchase.Manage"),
        ["MaterialSalesInvoices"] = new("MaterialSales.View", Manage: "MaterialSales.Manage"),
        ["MoneyDiary"] = new("MoneyDiary.View", Manage: "MoneyDiary.Manage"),
        ["FinancialReconciliation"] = new("FinancialReconciliation.View"),
        ["Payroll"] = new("Payroll.View", Manage: "Payroll.Manage"),
        ["EmployeeWalletTopUpRequests"] = new("Payroll.WalletTopUp.Manage", Uniform: "Payroll.WalletTopUp.Manage"),
        ["Wallet"] = new("Wallet.View"),
        ["ClientWalletTopUpRequests"] = new("ClientWalletTopUp.View", Manage: "ClientWalletTopUp.Manage"),
        ["CashBox"] = new("CashBox.View", Manage: "CashBox.Manage"),
        ["Receipts"] = new("Receipts.View"),
        ["CompanyBusiness"] = new("CompanyBusiness.View"),
        ["RenewalRequests"] = new("CollectionPointRenewals.View", Manage: "CollectionPointRenewals.Manage"),
        ["RenewalReminders"] = new("RenewalReminders.View", Manage: "RenewalReminders.Manage"),
        ["ErpHub"] = new("Erp.View"),
        ["ErpDossier"] = new("Erp.Dossier.View"),
        ["ErpCustomers"] = new("Erp.Customers.View", Manage: "Erp.Customers.Manage"),
        ["ErpSuppliers"] = new("Erp.Suppliers.View", Manage: "Erp.Suppliers.Manage"),
        ["CompanyEmployeeTasks"] = new("Erp.Tasks.View", Manage: "Erp.Tasks.Manage"),
        ["EmployeeRewardPenalties"] = new("Erp.Rewards.View", Manage: "Erp.Rewards.Manage"),
        ["CompanyAccounting"] = new("Erp.Accounting.View", Manage: "Erp.Accounting.Manage"),
        ["ErpReports"] = new("Erp.Reports.View"),
        ["Reports"] = new("Reports.View", Manage: "Reports.Manage"),
        ["Features"] = new("CompanySubscription.View", Manage: "CompanySubscription.Manage"),
        ["Admin"] = new("Employees.View", Manage: "Employees.Manage"),
        ["CollectionPoints"] = new("CollectionPointAccounts.View", "CollectionPointAccounts.Manage", "CollectionPointAccounts.Manage", "CollectionPointAccounts.Manage", "CollectionPointAccounts.Manage"),
        ["CompanySettings"] = new("CompanySettings.View", Manage: "CompanySettings.Manage"),
        ["CustomServices"] = new("CustomServices.View", Manage: "CustomServices.Manage"),
        ["Onboarding"] = new("CompanyDashboard.View", Uniform: "CompanyDashboard.View"),
        ["LaunchWizard"] = new("CompanyDashboard.View", Uniform: "CompanyDashboard.View")
    };

    public static bool TryResolve(
        string controller,
        string action,
        string httpMethod,
        string? listType,
        out EmployeePageRequirement requirement)
    {
        requirement = default;
        if (string.IsNullOrWhiteSpace(controller))
        {
            return false;
        }

        if (controller.Equals("Notifications", StringComparison.OrdinalIgnoreCase))
        {
            if (action.Equals("AcceptRequest", StringComparison.OrdinalIgnoreCase) ||
                action.Equals("RejectRequest", StringComparison.OrdinalIgnoreCase))
            {
                requirement = EmployeePageRequirement.Require("CollectionPointAccounts.Manage");
                return true;
            }

            requirement = EmployeePageRequirement.Allow();
            return true;
        }

        if (TrySpecial(controller, action, httpMethod, listType, out requirement))
        {
            return true;
        }

        if (controller.Equals("CompanyPayroll", StringComparison.OrdinalIgnoreCase))
        {
            controller = "Payroll";
        }

        if (!Pages.TryGetValue(controller, out PageSpec? spec))
        {
            return false;
        }

        string[] keys = ResolveSpec(spec, action, httpMethod);
        requirement = keys.Length == 0
            ? EmployeePageRequirement.Require()
            : EmployeePageRequirement.Require(keys);
        return true;
    }

    private static bool TrySpecial(
        string controller,
        string action,
        string httpMethod,
        string? listType,
        out EmployeePageRequirement requirement)
    {
        requirement = default;
        bool write = !HttpMethods.IsGet(httpMethod) && !HttpMethods.IsHead(httpMethod);

        if (controller.Equals("MikroTikProgramming", StringComparison.OrdinalIgnoreCase))
        {
            if (write && action.Equals("Delete", StringComparison.OrdinalIgnoreCase))
            {
                requirement = EmployeePageRequirement.Require("MikroTikProgramming.Manage");
                return true;
            }

            if (write || action.Equals("Wizard", StringComparison.OrdinalIgnoreCase) ||
                action.Equals("Generate", StringComparison.OrdinalIgnoreCase))
            {
                requirement = EmployeePageRequirement.Require("MikroTikProgramming.Generate");
                return true;
            }

            requirement = EmployeePageRequirement.Require("MikroTikProgramming.View", "MikroTikProgramming.Generate");
            return true;
        }

        if (controller.Equals("ErpHub", StringComparison.OrdinalIgnoreCase))
        {
            requirement = EmployeePageRequirement.Require("Erp.View", "Erp.Manage");
            return true;
        }

        if (controller.Equals("Dashboard", StringComparison.OrdinalIgnoreCase))
        {
            requirement = action.Equals("Operations", StringComparison.OrdinalIgnoreCase)
                ? EmployeePageRequirement.Require("Operations.View")
                : EmployeePageRequirement.Require("CompanyDashboard.View");
            return true;
        }

        if (controller.Equals("Admin", StringComparison.OrdinalIgnoreCase))
        {
            if (action.Equals("Index", StringComparison.OrdinalIgnoreCase))
            {
                string type = listType ?? "";
                requirement = type.Equals("points", StringComparison.OrdinalIgnoreCase)
                    ? EmployeePageRequirement.Require("CollectionPointAccounts.View")
                    : type.Equals("clients", StringComparison.OrdinalIgnoreCase)
                        ? EmployeePageRequirement.Require("PortalAccounts.View")
                        : EmployeePageRequirement.Require("Employees.View");
                return true;
            }

            if (action.Equals("DetailsEmployee", StringComparison.OrdinalIgnoreCase) && !write)
            {
                requirement = EmployeePageRequirement.Require("Employees.View");
                return true;
            }

            requirement = EmployeePageRequirement.Require("Employees.Manage");
            return true;
        }

        if (controller.Equals("Wallet", StringComparison.OrdinalIgnoreCase) &&
            action.Contains("TopUp", StringComparison.OrdinalIgnoreCase))
        {
            requirement = EmployeePageRequirement.Require("Wallet.TopUp");
            return true;
        }

        if (controller.Equals("Sector", StringComparison.OrdinalIgnoreCase))
        {
            if (action.Equals("RadioEngineering", StringComparison.OrdinalIgnoreCase))
            {
                requirement = EmployeePageRequirement.Require("Sectors.RadioEngineering");
                return true;
            }

            if (action.Equals("RadioMonitoring", StringComparison.OrdinalIgnoreCase))
            {
                requirement = EmployeePageRequirement.Require("Sectors.RadioMonitoring");
                return true;
            }
        }

        if (controller.Equals("Clients", StringComparison.OrdinalIgnoreCase))
        {
            if (action.Contains("Import", StringComparison.OrdinalIgnoreCase))
            {
                requirement = EmployeePageRequirement.Require("Clients.ImportFromServer");
                return true;
            }

            if (action.Equals("ContractTemplateSettings", StringComparison.OrdinalIgnoreCase))
            {
                requirement = write
                    ? EmployeePageRequirement.Require("SubscriberContract.Manage")
                    : EmployeePageRequirement.Require("SubscriberContract.View");
                return true;
            }

            if (action.Equals("MembershipContract", StringComparison.OrdinalIgnoreCase))
            {
                requirement = EmployeePageRequirement.Require("Clients.View");
                return true;
            }
        }

        if (controller.Equals("RequestsManagement", StringComparison.OrdinalIgnoreCase))
        {
            if (action.Contains("SpeedChange", StringComparison.OrdinalIgnoreCase))
            {
                if (action.Contains("Implement", StringComparison.OrdinalIgnoreCase))
                {
                    requirement = EmployeePageRequirement.Require("SpeedChange.Implement");
                }
                else if (action.Contains("Approve", StringComparison.OrdinalIgnoreCase) ||
                         action.Contains("Reject", StringComparison.OrdinalIgnoreCase))
                {
                    requirement = EmployeePageRequirement.Require("SpeedChange.Approve");
                }
                else
                {
                    requirement = EmployeePageRequirement.Require("Requests.View", "SpeedChange.Approve", "SpeedChange.Implement");
                }

                return true;
            }

            if (!write && action.Contains("Maintenance", StringComparison.OrdinalIgnoreCase))
            {
                requirement = EmployeePageRequirement.Require("Requests.View", "MaintenanceRequests.Manage");
                return true;
            }

            if (write && action.Contains("Maintenance", StringComparison.OrdinalIgnoreCase))
            {
                requirement = EmployeePageRequirement.Require("MaintenanceRequests.Manage");
                return true;
            }
        }

        if (controller.Equals("MaintenanceInvoices", StringComparison.OrdinalIgnoreCase) &&
            action.Contains("Pay", StringComparison.OrdinalIgnoreCase))
        {
            requirement = EmployeePageRequirement.Require("MaintenanceInvoices.Pay");
            return true;
        }

        if (controller.Equals("CustomerService", StringComparison.OrdinalIgnoreCase))
        {
            requirement = EmployeePageRequirement.Require(CustomerServiceKey(action, write));
            return true;
        }

        if (controller.Equals("CompanySettings", StringComparison.OrdinalIgnoreCase))
        {
            if (action.Equals("ChangeRequests", StringComparison.OrdinalIgnoreCase) ||
                action.Equals("Decide", StringComparison.OrdinalIgnoreCase))
            {
                requirement = EmployeePageRequirement.Require("CompanySettings.Approvals");
                return true;
            }

            requirement = write
                ? EmployeePageRequirement.Require("CompanySettings.Manage")
                : EmployeePageRequirement.Require("CompanySettings.View");
            return true;
        }

        if (controller.Equals("Reports", StringComparison.OrdinalIgnoreCase))
        {
            if (action is "Print" or "ExportExcel" or "ChargeForPrint")
            {
                requirement = EmployeePageRequirement.Require("Reports.Export");
                return true;
            }

            if (write || action.Equals("SaveTemplate", StringComparison.OrdinalIgnoreCase))
            {
                requirement = EmployeePageRequirement.Require("Reports.Manage");
                return true;
            }

            requirement = EmployeePageRequirement.Require("Reports.View");
            return true;
        }

        if (controller.Equals("Features", StringComparison.OrdinalIgnoreCase) &&
            action.Equals("RequestSubscription", StringComparison.OrdinalIgnoreCase))
        {
            requirement = EmployeePageRequirement.Require("CompanySubscription.Manage");
            return true;
        }

        if (controller.Equals("MoneyDiary", StringComparison.OrdinalIgnoreCase) &&
            action.Equals("Reconciliation", StringComparison.OrdinalIgnoreCase))
        {
            requirement = EmployeePageRequirement.Require("FinancialReconciliation.View");
            return true;
        }

        if (controller.Equals("Payroll", StringComparison.OrdinalIgnoreCase) &&
            action.Contains("WalletTopUp", StringComparison.OrdinalIgnoreCase))
        {
            requirement = EmployeePageRequirement.Require("Payroll.WalletTopUp.Manage");
            return true;
        }

        return false;
    }

    private static string CustomerServiceKey(string action, bool write)
    {
        if (action.Contains("Social", StringComparison.OrdinalIgnoreCase))
        {
            return write ? "CustomerService.Social.Manage" : "CustomerService.Social";
        }

        if (action.Contains("TechnicalReport", StringComparison.OrdinalIgnoreCase))
        {
            return write ? "CustomerService.TechnicalReports.Manage" : "CustomerService.TechnicalReports";
        }

        if (action.Contains("StudyReport", StringComparison.OrdinalIgnoreCase))
        {
            return write ? "CustomerService.StudyReports.Manage" : "CustomerService.StudyReports";
        }

        if (action.Contains("MikroTikScript", StringComparison.OrdinalIgnoreCase))
        {
            return write ? "CustomerService.MikroTikScripts.Manage" : "CustomerService.MikroTikScripts";
        }

        if (action.Contains("Workforce", StringComparison.OrdinalIgnoreCase) ||
            action.Contains("WorkReport", StringComparison.OrdinalIgnoreCase))
        {
            return write ? "CustomerService.Workforce.Manage" : "CustomerService.Workforce";
        }

        if (action.Contains("Agent", StringComparison.OrdinalIgnoreCase) &&
            !action.Contains("Desk", StringComparison.OrdinalIgnoreCase))
        {
            return write ? "CustomerService.Agents.Manage" : "CustomerService.Agents";
        }

        if (action.Contains("Training", StringComparison.OrdinalIgnoreCase) ||
            action.Contains("Knowledge", StringComparison.OrdinalIgnoreCase))
        {
            return write ? "CustomerService.Training.Manage" : "CustomerService.Training";
        }

        if (action.Contains("Desk", StringComparison.OrdinalIgnoreCase))
        {
            return "CustomerService.Desk";
        }

        if (action.Contains("Report", StringComparison.OrdinalIgnoreCase))
        {
            return "CustomerService.Report";
        }

        if (action.Contains("Settings", StringComparison.OrdinalIgnoreCase) ||
            action.Equals("RunProactiveNow", StringComparison.OrdinalIgnoreCase))
        {
            return write ? "CustomerService.Settings.Manage" : "CustomerService.Settings";
        }

        return "CustomerService.Inbox";
    }

    private static string[] ResolveSpec(PageSpec spec, string action, string httpMethod)
    {
        if (!string.IsNullOrWhiteSpace(spec.Uniform))
        {
            return [spec.Uniform];
        }

        bool get = HttpMethods.IsGet(httpMethod) || HttpMethods.IsHead(httpMethod);
        if (get && !IsWriteNamed(action))
        {
            return string.IsNullOrWhiteSpace(spec.Manage)
                ? [spec.View]
                : [spec.View, spec.Manage];
        }

        string? write = PickWrite(spec, action);
        if (string.IsNullOrWhiteSpace(write))
        {
            return get ? [spec.View] : [];
        }

        return [write];
    }

    private static string? PickWrite(PageSpec spec, string action)
    {
        if (Contains(action, "Delete", "Cancel", "Remove"))
        {
            return First(spec.Delete, spec.Manage, spec.Edit);
        }

        if (Contains(action, "Create", "Add", "Upload", "Register", "Finalize"))
        {
            return First(spec.Create, spec.Manage, spec.Edit);
        }

        if (Contains(action, "Edit", "Update", "Save", "Approve", "Reject", "Toggle", "Accept", "Assign",
                "Implement", "Reset", "Exchange", "Deposit", "Withdraw", "TopUp", "Sync", "Prepare",
                "Apply", "Mark", "Confirm", "Verify", "Send", "Decide", "Post", "Close", "Reopen",
                "Start", "Complete", "Charge", "Pay", "Fund", "Set"))
        {
            return First(spec.Edit, spec.Manage, spec.Create);
        }

        return First(spec.Manage, spec.Edit, spec.Create, spec.Delete);
    }

    private static bool IsWriteNamed(string action)
    {
        if (action.StartsWith("Get", StringComparison.OrdinalIgnoreCase) ||
            action.StartsWith("Search", StringComparison.OrdinalIgnoreCase) ||
            action.Equals("Settings", StringComparison.OrdinalIgnoreCase) ||
            action.Equals("Index", StringComparison.OrdinalIgnoreCase) ||
            action.Equals("Details", StringComparison.OrdinalIgnoreCase) ||
            action.Equals("Print", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return Contains(action, "Create", "Edit", "Delete", "Update", "Add", "Save", "Upload", "Remove",
            "Approve", "Reject", "Toggle", "Cancel", "Post", "Close", "Reopen", "Deposit", "Withdraw",
            "Exchange", "TopUp", "Finalize", "Register", "Decide", "Sync", "Prepare", "Apply", "Mark",
            "Confirm", "Verify", "Send", "Reset", "Implement", "Accept", "Assign", "Start", "Complete",
            "Set", "Charge", "Pay", "Fund");
    }

    private static bool Contains(string action, params string[] markers)
    {
        foreach (string marker in markers)
        {
            if (action.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string? First(params string?[] keys)
    {
        foreach (string? key in keys)
        {
            if (!string.IsNullOrWhiteSpace(key))
            {
                return key;
            }
        }

        return null;
    }
}
