using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ShellChromePolishTests
{
    [Fact]
    public void Shell_UsesSharedChromeClassesAndStylesheet()
    {
        string shell = File.ReadAllText(Find("RadaTik", "Views", "Shared", "_Shell.cshtml"));
        Assert.Contains("header-shell", shell);
        Assert.Contains("header-shell__inner", shell);
        Assert.Contains("shell-chrome.css", shell);
    }

    [Fact]
    public void ShellChromeCss_UsesAppShellScrollIsolation()
    {
        string css = File.ReadAllText(Find("RadaTik", "wwwroot", "css", "shell-chrome.css"))
            .Replace("\r\n", "\n");
        Assert.Contains(".header.header-shell", css);
        Assert.Contains(".sidebar.sidebar-pro", css);
        Assert.Contains("--shell-accent", css);
        Assert.Contains("sidebar-brand-sub", css);
        Assert.Contains("App Shell", css);
        Assert.Contains("overflow-y: auto", css);
        Assert.Contains("margin-inline-end: 0 !important", css);
        Assert.Contains("max-height: 100dvh", css);
        Assert.Contains("@media (min-width: 1200px)", css);
        Assert.Contains("@media (max-width: 1199.98px)", css);
        Assert.Contains("right: 0 !important", css);
        Assert.DoesNotContain("inset-inline-end: 0 !important", css);
        Assert.Contains("sidebar-wallet-balance", css);
        Assert.Contains("transform: none !important", css);
        Assert.Contains("span:not(.nav-icon)", css);
        Assert.Contains("sidebar-rail", css);
        Assert.Contains("sidebar-split", css);
        Assert.DoesNotContain("collapsed:is(:hover, :focus-within, .is-labels-open)", css);
        Assert.DoesNotContain(".sidebar.sidebar-pro {\n    position: relative;", css);
        Assert.DoesNotContain("margin-right: var(--sidebar-width)", css);
    }

    [Fact]
    public void LayoutJs_UsesDrawerBelowDesktop()
    {
        string js = File.ReadAllText(Find("RadaTik", "wwwroot", "js", "layout.js"));
        Assert.Contains("MOBILE_MAX = 1199", js);
        Assert.Contains("sidebar-drawer-close", js);
        Assert.Contains("radatik.sidebar.collapsed.v2", js);
        Assert.Contains("sidebar-rail", js);
        Assert.Contains("setupSidebarSplit", js);
        Assert.DoesNotContain("is-labels-open", js);
        Assert.DoesNotContain("TABLET_COLLAPSE_MAX", js);
    }

    [Fact]
    public void Shell_ShowsSidebarToggleOnDesktopAndPhone()
    {
        string shell = File.ReadAllText(Find("RadaTik", "Views", "Shared", "_Shell.cshtml"));
        Assert.Contains("id=\"sidebarToggle\"", shell);
        Assert.DoesNotContain("d-lg-none\" id=\"sidebarToggle\"", shell);
        Assert.DoesNotContain("sidebarToggle\" type=\"button\" aria-label=\"فتح القائمة\"", shell);
        Assert.Contains("aria-controls=\"sidebar\"", shell);
    }

    [Fact]
    public void LayoutCss_UsesInFlowSidebarWithoutDoubleInset()
    {
        string css = File.ReadAllText(Find("RadaTik", "wwwroot", "css", "layout.css"))
            .Replace("\r\n", "\n");
        Assert.Contains("flex: 0 0 var(--sidebar-width)", css);
        Assert.DoesNotContain(".main-content {\n    flex: 1;\n    margin-right: var(--sidebar-width);", css);
    }

    [Fact]
    public void MainCss_ImportsShellChrome()
    {
        string main = File.ReadAllText(Find("RadaTik", "wwwroot", "css", "main.css"));
        Assert.Contains("shell-chrome.css", main);
    }

    [Fact]
    public void HeaderUserDropdown_UsesFixedPopperAndStartAlignment()
    {
        string view = File.ReadAllText(Find("RadaTik", "Views", "Shared", "_HeaderUserDropdown.cshtml"));
        Assert.Contains("data-bs-popper-config", view);
        Assert.Contains("\"strategy\":\"fixed\"", view);
        Assert.Contains("dropdown-menu-start", view);
        Assert.DoesNotContain("dropdown-menu-end header-user-dropdown", view);
    }

    [Fact]
    public void ShellChromeCss_KeepsHeaderUserMenuUnclipped()
    {
        string css = File.ReadAllText(Find("RadaTik", "wwwroot", "css", "shell-chrome.css"));
        Assert.Contains("header-user-wrapper", css);
        Assert.Contains("overflow: visible", css);
    }

    [Fact]
    public void SystemAdminAreaCss_DoesNotClipHeaderUserMenuOnMainContent()
    {
        string css = File.ReadAllText(Find("RadaTik", "wwwroot", "areas", "SystemAdmin", "css", "area.css"));
        Assert.Contains("لا على main-content حتى لا تُقص قائمة اسم المستخدم", css);
        Assert.Contains("z-index: 1040", css);
        Assert.DoesNotContain(
            ".admin-dashboard-page .main-content,\r\n    .company-dashboard-page .main-content {\r\n        min-width: 0;\r\n        width: 100%;\r\n        max-width: 100%;\r\n        overflow-x: clip;",
            css.Replace("\n", "\r\n"));
    }

    [Fact]
    public void LayoutJs_HasUserMenuFallbackWhenDropdownIsClipped()
    {
        string js = File.ReadAllText(Find("RadaTik", "wwwroot", "js", "layout.js"));
        Assert.Contains("openUserMenuFallback", js);
        Assert.Contains("header-user-dropdown--fallback-open", js);
    }

    [Fact]
    public void ShellAndLayout_ResolveDisplayNameViaHelper()
    {
        string shell = File.ReadAllText(Find("RadaTik", "Views", "Shared", "_Shell.cshtml"));
        string layout = File.ReadAllText(Find("RadaTik", "Views", "Shared", "_Layout.cshtml"));
        Assert.Contains("CurrentUserDisplayName.ResolveAsync", shell);
        Assert.Contains("CurrentUserDisplayName.ResolveAsync", layout);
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
