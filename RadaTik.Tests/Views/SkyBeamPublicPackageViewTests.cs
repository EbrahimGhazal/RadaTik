using Xunit;

namespace RadaTik.Tests.Views;

public sealed class SkyBeamPublicPackageViewTests
{
    [Theory]
    [InlineData("RadaTik", "Areas", "SkyBeam", "Views", "Public", "Index.cshtml")]
    [InlineData("RadaTik", "Views", "Public", "Index.cshtml")]
    public void HomePage_ShowsDownloadSpeedWithoutDuplicatedUnit(params string[] relativeParts)
    {
        string view = Read(relativeParts);
        Assert.Contains("@profile.DownloadSpeed", view);
        Assert.Contains("@profile.DownloadSpeedUnit", view);
        Assert.Contains("@profile.EffectiveUploadSpeedDisplay", view);
        Assert.DoesNotContain("DownloadSpeedDisplay</span>", view);
        Assert.DoesNotContain("package-speed-unit\">Mbps", view);
        Assert.DoesNotContain("أسرع إنترنت في المنطقة", view);
        Assert.DoesNotContain("24/7", view);
        Assert.DoesNotContain("مدار الساعة", view);
    }

    [Theory]
    [InlineData("RadaTik", "Areas", "SkyBeam", "Views", "Public", "Packages.cshtml")]
    [InlineData("RadaTik", "Views", "Public", "Packages.cshtml")]
    public void PackagesPage_ShowsDownloadAndUploadFromProfileUnits(params string[] relativeParts)
    {
        string view = Read(relativeParts);
        Assert.Contains("@profile.DownloadSpeed", view);
        Assert.Contains("@profile.DownloadSpeedUnit", view);
        Assert.Contains("@profile.EffectiveUploadSpeedDisplay", view);
        Assert.DoesNotContain("package-speed-unit\">Mbps", view);
        Assert.DoesNotContain("مدار الساعة", view);
        Assert.DoesNotContain("اتصال آمن ومشفر", view);
    }

    [Theory]
    [InlineData("RadaTik", "Areas", "SkyBeam", "Views", "Public", "Services.cshtml")]
    [InlineData("RadaTik", "Views", "Public", "Services.cshtml")]
    public void ServicesPage_AvoidsUnverifiedFreeOffersAndAroundTheClockClaims(params string[] relativeParts)
    {
        string view = Read(relativeParts);
        Assert.Contains("فحص الإشارة", view);
        Assert.DoesNotContain("راوتر مجاني", view);
        Assert.DoesNotContain("تركيب مجاني", view);
        Assert.DoesNotContain("تركيب مجاناً", view);
        Assert.DoesNotContain("سرعات تصل حتى 100 Mbps", view);
        Assert.DoesNotContain("دعم 24/7", view);
        Assert.DoesNotContain("مدار الساعة", view);
        Assert.DoesNotContain("SLA ضمان مستوى الخدمة", view);
    }

    [Theory]
    [InlineData("RadaTik", "Areas", "SkyBeam", "Views", "Shared", "_PublicLayout.cshtml")]
    [InlineData("RadaTik", "Views", "Shared", "_PublicLayout.cshtml")]
    public void PublicLayout_FooterUsesOfficialSupportPhone(params string[] relativeParts)
    {
        string layout = Read(relativeParts);
        Assert.Contains("PublicSeo.CustomerSupportPhone.LocalDisplay", layout);
        Assert.DoesNotContain("مدار الساعة", layout);
        Assert.DoesNotContain("شركة رائدة", layout);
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
