using Microsoft.AspNetCore.Authorization;
using RadaTik.Helpers;

namespace RadaTik.Routing;

public static partial class RouteMappingExtensions
{
    private static void MapPublicSiteRoutes(this WebApplication app)
    {
        app.MapControllerRoute(
            name: "skyBeam-home",
            pattern: "skyBeam",
            defaults: new { area = "SkyBeam", controller = "Public", action = "Index" });

        app.MapAreaControllerRoute(
            name: "skyBeam-area",
            areaName: "SkyBeam",
            pattern: "skyBeam/{action=Index}/{id?}",
            defaults: new { controller = "Public" });

        app.MapControllerRoute(
            name: "radatik-home",
            pattern: "RadaTik",
            defaults: new { area = "RadaTik", controller = "Public", action = "Index" });

        app.MapControllerRoute(
            name: "radatik-apps-android",
            pattern: "RadaTik/Apps/android",
            defaults: new { area = "RadaTik", controller = "Public", action = "DownloadAndroid" });

        app.MapControllerRoute(
            name: "radatik-download-android",
            pattern: "RadaTik/DownloadAndroid",
            defaults: new { area = "RadaTik", controller = "Public", action = "DownloadAndroid" });

        app.MapControllerRoute(
            name: "radatik-download-collection",
            pattern: "RadaTik/DownloadCollection",
            defaults: new { area = "RadaTik", controller = "Public", action = "DownloadCollection" });

        app.MapControllerRoute(
            name: "radatik-download-employee",
            pattern: "RadaTik/DownloadEmployee",
            defaults: new { area = "RadaTik", controller = "Public", action = "DownloadEmployee" });

        app.MapControllerRoute(
            name: "radatik-download-company",
            pattern: "RadaTik/DownloadCompany",
            defaults: new { area = "RadaTik", controller = "Public", action = "DownloadCompany" });

        app.MapControllerRoute(
            name: "radatik-outdoor-wifi-en",
            pattern: "RadaTik/outdoor-wifi",
            defaults: new { area = "RadaTik", controller = "Public", action = "OutdoorWifi" });

        app.MapControllerRoute(
            name: "radatik-wifi-outdoor-en",
            pattern: "RadaTik/wifi-outdoor",
            defaults: new { area = "RadaTik", controller = "Public", action = "OutdoorWifi" });

        app.MapControllerRoute(
            name: "radatik-wireless-internet-en",
            pattern: "RadaTik/wireless-internet",
            defaults: new { area = "RadaTik", controller = "Public", action = "OutdoorWifi" });

        app.MapControllerRoute(
            name: "radatik-latakia-en",
            pattern: "RadaTik/latakia",
            defaults: new { area = "RadaTik", controller = "Public", action = "Latakia" });

        app.MapControllerRoute(
            name: "radatik-latakia-wireless",
            pattern: "RadaTik/wireless-internet-latakia",
            defaults: new { area = "RadaTik", controller = "Public", action = "Latakia" });

        app.MapControllerRoute(
            name: "radatik-skybeam-brand",
            pattern: "RadaTik/skybeam",
            defaults: new { area = "RadaTik", controller = "Public", action = "About" });

        app.MapControllerRoute(
            name: "radatik-knowledge-en",
            pattern: "RadaTik/knowledge",
            defaults: new { area = "RadaTik", controller = "Public", action = "Knowledge" });

        app.MapControllerRoute(
            name: "radatik-knowledge-base",
            pattern: "RadaTik/knowledge-base",
            defaults: new { area = "RadaTik", controller = "Public", action = "Knowledge" });

        app.MapControllerRoute(
            name: "radatik-cctv-en",
            pattern: "RadaTik/cctv",
            defaults: new { area = "RadaTik", controller = "Public", action = "Cctv" });

        app.MapControllerRoute(
            name: "radatik-cameras-en",
            pattern: "RadaTik/cameras",
            defaults: new { area = "RadaTik", controller = "Public", action = "Cctv" });

        app.MapControllerRoute(
            name: "radatik-software-en",
            pattern: "RadaTik/software",
            defaults: new { area = "RadaTik", controller = "Public", action = "Software" });

        app.MapControllerRoute(
            name: "radatik-web-development-en",
            pattern: "RadaTik/web-development",
            defaults: new { area = "RadaTik", controller = "Public", action = "Software" });

        app.MapAreaControllerRoute(
            name: "radatik-area",
            areaName: "RadaTik",
            pattern: "RadaTik/{action=Index}/{id?}",
            defaults: new { controller = "Public" });

        // توافق مع الروابط القديمة /Public/*
        app.MapControllerRoute(
            name: "legacy-public-root",
            pattern: "Public/{action=Index}/{id?}",
            defaults: new { area = "SkyBeam", controller = "Public" });

        app.MapControllerRoute(
            name: "robots-txt",
            pattern: "robots.txt",
            defaults: new { area = "RadaTik", controller = "Public", action = "Robots" });

        app.MapControllerRoute(
            name: "sitemap-xml",
            pattern: "sitemap.xml",
            defaults: new { area = "RadaTik", controller = "Public", action = "Sitemap" });

        app.MapGet("/llms.txt", (HttpContext http) =>
            Results.Text(PublicSeo.LlmsTxt(PublicSeo.PublicBaseUrl(http.Request)), "text/plain; charset=utf-8"))
            .AllowAnonymous();

        app.MapGet("/llms-full.txt", (HttpContext http) =>
            Results.Text(PublicSeo.LlmsFullTxt(PublicSeo.PublicBaseUrl(http.Request)), "text/plain; charset=utf-8"))
            .AllowAnonymous();

        app.MapGet("/.well-known/security.txt", () =>
            Results.Text(PublicSeo.SecurityTxt(), "text/plain; charset=utf-8"))
            .AllowAnonymous();

        // الصفحة الجذرية → الموقع العام بعنوانه القانوني
        app.MapGet("/", () => Results.Redirect("/RadaTik", permanent: true))
            .AllowAnonymous();
    }
}
