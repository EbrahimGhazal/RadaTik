using Xunit;

namespace RadaTik.Tests.Views;

public sealed class LoginCssImportantFlagsTests
{
    [Fact]
    public void LoginCss_KeepsOnlyFlagsThatPreserveLoginAppearance()
    {
        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "css", "login.css"));
        int flags = css.Split("!important", StringSplitOptions.None).Length - 1;

        Assert.Equal(7, flags);
        Assert.Contains("display: none !important;", css);
        Assert.Contains("display: block !important;", css);
        Assert.Contains("background: #0F766E !important;", css);
        Assert.Contains("color: #0F766E !important;", css);
        Assert.Contains("color: #2DD4BF !important;", css);
        Assert.Contains("color: #0B5C56 !important;", css);
        Assert.DoesNotContain("color: #6B7280 !important;", css);
        Assert.DoesNotContain("color: #94a3b8 !important;", css);
        Assert.Contains(".login-role-chips span", css);
        Assert.DoesNotContain("color: #ffffff !important;", css);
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
