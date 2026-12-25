using System.Text.RegularExpressions;
using Xunit;

namespace RadaTik.Tests.Services;

/// <summary>
/// يمنع رجوع فتح اتصال MikroTik خارج بوابة MikroTikConnectionSupport.
/// </summary>
public sealed class MikroTikConnectionGatewayContractTests
{
    private static readonly Regex ForbiddenOpen = new(
        @"ConnectionFactory\.(OpenConnection|CreateConnection)\s*\(",
        RegexOptions.Compiled);

    [Fact]
    public void Production_sources_open_MikroTik_only_via_connection_support()
    {
        string root = FindRepoRoot();
        string radatik = Path.Combine(root, "RadaTik");
        string gatewayFile = Path.Combine(radatik, "Services", "MikroTik", "MikroTikConnectionSupport.cs");
        Assert.True(File.Exists(gatewayFile), "MikroTikConnectionSupport.cs missing");

        List<string> offenders = [];
        foreach (string file in Directory.EnumerateFiles(radatik, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith("MikroTikConnectionSupport.cs", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string text = File.ReadAllText(file);
            if (ForbiddenOpen.IsMatch(text))
            {
                offenders.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
            }
        }

        Assert.True(
            offenders.Count == 0,
            "ConnectionFactory open/create must stay inside MikroTikConnectionSupport. Offenders:\n"
            + string.Join("\n", offenders));
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "RadaTik.sln"))
                || Directory.Exists(Path.Combine(dir.FullName, "RadaTik")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root from test base directory.");
    }
}
