using Xunit;

namespace RadaTik.Tests.Views;

public sealed class SharedCssImportantFlagsTests
{
    [Fact]
    public void UiPolishCss_KeepsOnlyFlagsThatPreserveSharedAppearance()
    {
        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "css", "ui-polish.css"));
        int flags = css.Split("!important", StringSplitOptions.None).Length - 1;

        Assert.Equal(62, flags);
        Assert.Contains("background: var(--bg-card, #12201c) !important;", css);
        Assert.Contains("color: #ffffff !important;", css);
        Assert.Contains("[data-theme=\"dark\"]", css);
    }

    [Fact]
    public void PrimaryBtnContrastCss_KeepsOnlyFlagsThatPreserveButtonAppearance()
    {
        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "css", "primary-btn-contrast.css"));
        int flags = css.Split("!important", StringSplitOptions.None).Length - 1;

        Assert.Equal(96, flags);
        Assert.Contains("background: var(--btn-primary-bg) !important;", css);
        Assert.Contains("color: var(--text-on-primary) !important;", css);
        Assert.Contains("-webkit-text-fill-color: var(--text-on-primary) !important;", css);
    }

    [Fact]
    public void FirstSharedSection_KeepsOnlyFlagsThatPreserveComparedAppearance()
    {
        Assert.Equal(0, CountFlags("main.css"));
        Assert.Equal(0, CountFlags("components.css"));
        Assert.Equal(5, CountFlags("page-chrome.css"));
        Assert.Equal(0, CountFlags("role-nav-search.css"));

        string pageChrome = File.ReadAllText(FindFile("RadaTik", "wwwroot", "css", "page-chrome.css"));
        Assert.Contains("border: 1px solid var(--page-hero-border) !important;", pageChrome);
        Assert.Contains("var(--page-hero-bg) !important;", pageChrome);
        Assert.Contains("box-shadow: var(--page-card-shadow) !important;", pageChrome);
        Assert.Contains("color: #fff !important;", pageChrome);
    }

    [Fact]
    public void ResponsiveSpaCss_DropsOnlyFlagsCoveredByComparedPages()
    {
        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "css", "radatik-responsive-spa.css"));
        int flags = css.Split("!important", StringSplitOptions.None).Length - 1;

        Assert.Equal(21, flags);
        Assert.Contains("max-width: none !important;", css);
        Assert.Contains("max-height: none !important;", css);
        Assert.Contains("display: none !important;", css);
        Assert.Contains("color: var(--text-muted);", css);
        Assert.DoesNotContain("color: var(--text-muted) !important;", css);
    }

    private static int CountFlags(string fileName)
    {
        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "css", fileName));
        return css.Split("!important", StringSplitOptions.None).Length - 1;
    }

    private static string FindFile(params string[] relativeParts)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(new[] { dir }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException(Path.Combine(relativeParts));
    }
}
