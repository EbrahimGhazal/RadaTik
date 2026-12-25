namespace RadaTik.Routing;

public static partial class RouteMappingExtensions
{
    private static void MapRegulatoryPortalRoutes(this WebApplication app)
    {
        app.MapControllerRoute(
            name: "regulatory-dashboard",
            pattern: "regulatory/dashboard",
            defaults: new { area = "RegulatoryPortal", controller = "Dashboard", action = "Index" });

        app.MapControllerRoute(
            name: "regulatory-sectors",
            pattern: "regulatory/sectors",
            defaults: new { area = "RegulatoryPortal", controller = "Dashboard", action = "Sectors" });

        app.MapControllerRoute(
            name: "regulatory-servers",
            pattern: "regulatory/servers",
            defaults: new { area = "RegulatoryPortal", controller = "Dashboard", action = "Servers" });

        app.MapControllerRoute(
            name: "regulatory-clients",
            pattern: "regulatory/clients",
            defaults: new { area = "RegulatoryPortal", controller = "Dashboard", action = "Clients" });

        app.MapControllerRoute(
            name: "regulatory-employees",
            pattern: "regulatory/employees",
            defaults: new { area = "RegulatoryPortal", controller = "Dashboard", action = "Employees" });

        app.MapAreaControllerRoute(
            name: "regulatory-area",
            areaName: "RegulatoryPortal",
            pattern: "regulatory/{controller=Dashboard}/{action=Index}/{id?}");
    }
}
