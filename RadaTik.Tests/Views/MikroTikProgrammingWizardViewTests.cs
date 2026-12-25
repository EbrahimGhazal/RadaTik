using RadaTik.Domain.MikroTikProgramming;
using Xunit;

namespace RadaTik.Tests.Views;

public sealed class MikroTikProgrammingWizardViewTests
{
    [Fact]
    public void Wizard_UsesStepsHintsAndKeepsGenerateFieldNames()
    {
        string view = Read("RadaTik", "Areas", "CompanyAdmin", "Views", "MikroTikProgramming", "Wizard.cshtml");
        Assert.Contains("data-mt-step=\"1\"", view);
        Assert.Contains("data-mt-step=\"2\"", view);
        Assert.Contains("data-mt-wizard", view);
        Assert.Contains("name=\"lanPortsCsv\"", view);
        Assert.Contains("name=\"profileLines\"", view);
        Assert.Contains("partial name=\"_Hint\"", view);
        Assert.Contains("mt-prog-advanced", view);
        Assert.Contains("data-mt-radius-fields", view);
        Assert.Contains("data-mt-wan-static", view);
        Assert.Contains("data-mt-wan-pppoe", view);
        Assert.Contains("no-select2", view);
        Assert.DoesNotContain("RADIUS عند الحاجة", view);
    }

    [Fact]
    public void HintPartial_RendersCircledInfoButton()
    {
        string partial = Read("RadaTik", "Areas", "CompanyAdmin", "Views", "MikroTikProgramming", "_Hint.cshtml");
        Assert.Contains("mt-prog-hint", partial);
        Assert.Contains("data-mt-hint", partial);
        Assert.Contains(">i</button>", partial);
    }

    [Fact]
    public void HintCatalog_ExplainsImportantWizardDecisions()
    {
        Assert.Contains("Winbox", MikroTikWizardHints.Get("routeros").Body);
        Assert.Contains("المزوّد", MikroTikWizardHints.Get("wan-port").Body);
        Assert.Equal("منفذ الإنترنت", MikroTikWizardHints.Get("wan-port").Title);
        Assert.Contains("Winbox", MikroTikWizardHints.Get("mgmt").Body);
        Assert.Contains("MikroTik", MikroTikWizardHints.Get("generate").Body);
        Assert.True(MikroTikWizardHints.All.Count >= 16);
    }

    [Fact]
    public void WizardAssets_SupportStepsAndTapHints()
    {
        string js = Read("RadaTik", "wwwroot", "js", "mikrotik-programming.js");
        string css = Read("RadaTik", "wwwroot", "css", "mikrotik-programming.css");
        Assert.Contains("data-mt-next", js);
        Assert.Contains("showStep", js);
        Assert.Contains("data-mt-pppoe-block", js);
        Assert.Contains("data-mt-hotspot-block", js);
        Assert.Contains("openHint", js);
        Assert.Contains("pointer: fine", js);
        Assert.Contains(".mt-prog-hint", css);
        Assert.Contains(".mt-prog-steps", css);
        Assert.Contains("data-wan-mode=\"2\"", css);
        Assert.Contains("select2:select", js);
    }

    private static string Read(params string[] relativeParts)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(new[] { dir }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
            {
                return File.ReadAllText(candidate);
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException(Path.Combine(relativeParts));
    }
}
