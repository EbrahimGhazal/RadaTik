using System.Text.RegularExpressions;
using Xunit;

namespace RadaTik.Tests.Services;

/// <summary>
/// Controllers/Areas يجب ألا تحقن concretes الخاصة بـ MikroTik؛ الواجهات فقط.
/// </summary>
public sealed class MikroTikDipBoundaryContractTests
{
    private static readonly Regex ForbiddenCtorInjection = new(
        @"\b(MikroTikService|MikroTikUserService|MikroTikUserImportService|MikroTikSectorsService)\b",
        RegexOptions.Compiled);

    [Fact]
    public void Controllers_and_Areas_inject_MikroTik_interfaces_not_concretes()
    {
        string root = FindRepoRoot();
        string[] roots =
        [
            Path.Combine(root, "RadaTik", "Controllers"),
            Path.Combine(root, "RadaTik", "Areas")
        ];

        List<string> offenders = [];
        foreach (string baseDir in roots.Where(Directory.Exists))
        {
            foreach (string file in Directory.EnumerateFiles(baseDir, "*Controller*.cs", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                // تجاهل خصائص نموذج Profile.MikroTikService (سلسلة خدمة PPP)
                string scrubbed = Regex.Replace(
                    text,
                    @"MikroTikService\s*=",
                    "ProfileServiceField=");
                if (ForbiddenCtorInjection.IsMatch(scrubbed))
                {
                    // استثناء أسماء المتغيرات ذات الواجهة إن وُجدت بالخطأ — افحص وجود النوع كمعامل
                    if (Regex.IsMatch(
                            scrubbed,
                            @"\b(MikroTikService|MikroTikUserService|MikroTikUserImportService|MikroTikSectorsService)\s+\w+\s*[,\)\n]"))
                    {
                        offenders.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
                    }
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "Controllers must depend on IMikroTik* only. Offenders:\n" + string.Join("\n", offenders));
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "RadaTik")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root.");
    }
}
