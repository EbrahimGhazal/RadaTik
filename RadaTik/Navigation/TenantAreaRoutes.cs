using Microsoft.AspNetCore.Mvc.Rendering;

namespace RadaTik.Navigation;

/// <summary>أسماء المسارات التي تختلف بين مدير الشركة والموظف عند مشاركة نفس العرض.</summary>
public static class TenantAreaRoutes
{
    public const string EmployeeArea = "CompanyEmployee";
    public const string AdminArea = "CompanyAdmin";

    public static bool IsEmployeeArea(ViewContext viewContext) =>
        string.Equals(
            viewContext.RouteData.Values["area"]?.ToString(),
            EmployeeArea,
            StringComparison.OrdinalIgnoreCase);

    public static string CurrentArea(ViewContext viewContext) =>
        IsEmployeeArea(viewContext) ? EmployeeArea : AdminArea;

    public static string RequestsManagement(ViewContext viewContext) =>
        IsEmployeeArea(viewContext) ? "employee-requestsManagement" : "networkManager-requestsManagement";

    public static string Calibration(ViewContext viewContext) =>
        IsEmployeeArea(viewContext) ? "employee-calibration" : "networkManager-calibration";
}
