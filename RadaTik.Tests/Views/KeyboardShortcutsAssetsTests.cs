using Xunit;

namespace RadaTik.Tests.Views;

public sealed class KeyboardShortcutsAssetsTests
{
    [Fact]
    public void KeyboardShortcutsJs_DefinesPhase1Bindings()
    {
        string js = File.ReadAllText(Find("RadaTik", "wwwroot", "js", "keyboard-shortcuts.js"));
        Assert.Contains("window.RadatikShortcuts", js);
        Assert.Contains("focusSearch", js);
        Assert.Contains("showHelp", js);
        Assert.Contains("selectAllVisible", js);
        Assert.Contains("selectRange", js);
        Assert.Contains("Shift", js);
        Assert.Contains("arrowdown", js);
        Assert.Contains("Ctrl", js);
        Assert.Contains("btnBulkFreezeSelected", js);
    }

    [Fact]
    public void ShellAndLayout_IncludeKeyboardShortcutsAssets()
    {
        string shell = File.ReadAllText(Find("RadaTik", "Views", "Shared", "_Shell.cshtml"));
        string layout = File.ReadAllText(Find("RadaTik", "Views", "Shared", "_Layout.cshtml"));

        Assert.Contains("keyboard-shortcuts.css", shell);
        Assert.Contains("keyboard-shortcuts.js", shell);
        Assert.Contains("keyboard-shortcuts.css", layout);
        Assert.Contains("keyboard-shortcuts.js", layout);
    }

    [Fact]
    public void KeyboardShortcutsCss_StylesHelpModal()
    {
        string css = File.ReadAllText(Find("RadaTik", "wwwroot", "css", "keyboard-shortcuts.css"));
        Assert.Contains("radatik-shortcuts-help", css);
        Assert.Contains("radatik-shortcuts-list", css);
        Assert.Contains("kbd", css);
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
