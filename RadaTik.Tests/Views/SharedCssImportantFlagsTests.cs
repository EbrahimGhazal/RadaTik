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
