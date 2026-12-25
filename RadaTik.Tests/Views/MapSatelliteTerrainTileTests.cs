using Xunit;

namespace RadaTik.Tests.Views;

public sealed class MapSatelliteTerrainTileTests
{
    private static readonly string[] MapViews =
    [
        Path.Combine("RadaTik", "Views", "Shared", "_ReceiverCreateMapScripts.cshtml"),
        Path.Combine("RadaTik", "Areas", "CompanyAdmin", "Views", "Receiver", "Edit.cshtml"),
        Path.Combine("RadaTik", "Views", "AntennaCalibration", "Index.cshtml"),
        Path.Combine("RadaTik", "Areas", "CompanyAdmin", "Views", "Sector", "Index.cshtml"),
        Path.Combine("RadaTik", "Areas", "CompanyAdmin", "Views", "Sector", "Create.cshtml"),
        Path.Combine("RadaTik", "Areas", "CompanyAdmin", "Views", "Sector", "Edit.cshtml"),
        Path.Combine("RadaTik", "Areas", "CompanyAdmin", "Views", "Sector", "Details.cshtml"),
    ];

    [Fact]
    public void SatelliteAndTerrainLayers_UseEsriTilesAllowedByCsp()
    {
        foreach (string relative in MapViews)
        {
            string text = File.ReadAllText(FindFile(relative.Split(Path.DirectorySeparatorChar)));
            Assert.Contains("World_Imagery/MapServer/tile/{z}/{y}/{x}", text);
            Assert.Contains("World_Topo_Map/MapServer/tile/{z}/{y}/{x}", text);
            Assert.DoesNotContain("google.com/vt", text);
            Assert.DoesNotContain("opentopomap.org", text);
        }

        string clientEdit = File.ReadAllText(FindFile("RadaTik", "wwwroot", "js", "client-edit.js"));
        Assert.Contains("World_Imagery/MapServer/tile/{z}/{y}/{x}", clientEdit);
        Assert.DoesNotContain("google.com/vt", clientEdit);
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

        throw new FileNotFoundException("لم يتم العثور على الملف: " + Path.Combine(relativeParts));
    }
}
