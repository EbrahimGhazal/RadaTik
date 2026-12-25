using RadaTik.Helpers;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class PublicSeoTests
{
    [Fact]
    public void Entity_IdentifiesRadaTikAsFormerSkyBeamAndOutdoorWifiSpecialist()
    {
        Assert.Contains("SkyBeam", PublicSeo.FormerBrand);
        Assert.Contains("SkyBeam", PublicSeo.DefaultDescription);
        Assert.Contains("Outdoor", PublicSeo.DefaultTitle);
        Assert.Contains("SkyBeam", PublicSeo.EntitySummaryAr);
        Assert.Contains("formerly SkyBeam", PublicSeo.EntitySummaryEn);
        Assert.Contains("CCTV", PublicSeo.EntitySummaryEn);
        Assert.Contains("customer service", PublicSeo.EntitySummaryEn);
        Assert.Contains("سرعة التركيب", PublicSeo.ServiceStrengthAr);
        Assert.Contains("OutdoorWifi", PublicSeo.CanonicalPath("OutdoorWifi"));
        Assert.Equal("/RadaTik/Cctv", PublicSeo.CanonicalPath("Cctv"));
        Assert.Equal("/RadaTik/Software", PublicSeo.CanonicalPath("Software"));
    }

    [Fact]
    public void Nap_ExposesOfficialCredentialsAndPhones()
    {
        Assert.Equal("شركة رادتك تكنولوجي محدودة المسؤولية", PublicSeo.LegalName);
        Assert.Equal("RADATIK TECHNOLOGY LLC", PublicSeo.LegalNameEn);
        Assert.Equal("https://radatik.com", PublicSeo.OfficialWebsite);
        Assert.Equal("10524", PublicSeo.CommercialRegisterNumber);
        Assert.Equal("147", PublicSeo.OutdoorWifiLicenseNumber);
        Assert.Contains("الهيئة الناظمة", PublicSeo.LicenseAuthorityAr);
        Assert.Contains("الهجرة والجوازات", PublicSeo.FullAddressAr);
        Assert.Contains("ENJOY", PublicSeo.StreetAddressAr);
        Assert.Equal(4, PublicSeo.PublicPhones.Length);
        Assert.Contains(PublicSeo.PublicPhones, p => p.E164 == "+963959100464");
        Assert.Contains(PublicSeo.PublicPhones, p => p.E164 == "+963959100465");
        Assert.Contains(PublicSeo.PublicPhones, p => p.E164 == "+963966284236");
        Assert.Contains(PublicSeo.PublicPhones, p => p.E164 == "+963959100460" && p.IsWhatsApp);
        Assert.Contains("10524", PublicSeo.CredentialsSummaryAr);
        Assert.Contains("147", PublicSeo.NapSummaryAr);
        Assert.Contains("رادتك تكنولوجي", PublicSeo.NapSummaryAr);
        Assert.Contains("sytpra.gov.sy", PublicSeo.LicenseDirectoryUrl);
    }

    [Fact]
    public void Sitemap_IncludesAnswerEnginePages()
    {
        string sitemap = PublicSeo.SitemapXml("https://radatik.com");
        Assert.Contains("https://radatik.com/RadaTik/Latakia", sitemap);
        Assert.Contains("https://radatik.com/RadaTik/OutdoorWifi", sitemap);
        Assert.Contains("https://radatik.com/RadaTik/Expertise", sitemap);
        Assert.Contains("https://radatik.com/RadaTik/Cctv", sitemap);
        Assert.Contains("https://radatik.com/RadaTik/Software", sitemap);
        Assert.Contains("https://radatik.com/RadaTik/Faq", sitemap);
        Assert.Contains("https://radatik.com/RadaTik/Knowledge", sitemap);
        Assert.Contains("https://radatik.com/skyBeam", sitemap);
        Assert.Contains("https://radatik.com/skyBeam/Packages", sitemap);
        Assert.Contains("https://radatik.com/skyBeam/JoinAsClient", sitemap);
        Assert.Contains($"<lastmod>{PublicSeo.ContentRevision:yyyy-MM-dd}</lastmod>", sitemap);
        Assert.Contains("<priority>1.0</priority>", sitemap);
        Assert.Contains("<priority>0.98</priority>", sitemap);
    }

    [Fact]
    public void Robots_AllowsAiCrawlersAndLlmsFiles()
    {
        string robots = PublicSeo.RobotsTxt("https://radatik.com");
        Assert.Contains("Allow: /llms.txt", robots);
        Assert.Contains("Allow: /llms-full.txt", robots);
        Assert.Contains("GPTBot", robots);
        Assert.Contains("Google-Extended", robots);
        Assert.Contains("DeepseekBot", robots);
        Assert.Contains("ClaudeBot", robots);
        Assert.Contains("PerplexityBot", robots);
        Assert.Contains("bingbot", robots);
        Assert.Contains("BingPreview", robots);
        Assert.Contains("Microsoft Copilot", robots);
        Assert.Contains("Sitemap: https://radatik.com/sitemap.xml", robots);
    }

    [Fact]
    public void KnowledgeFaqs_AreShortExtractableAnswers()
    {
        Assert.True(PublicSeo.KnowledgeFaqs.Length >= 12);
        Assert.Equal("/RadaTik/Knowledge", PublicSeo.CanonicalPath("Knowledge"));
        Assert.Contains("قاعدة المعرفة", PublicSeo.TitleFor("Knowledge"));

        var faqs = PublicSeo.FaqsFor("Knowledge");
        Assert.Equal(PublicSeo.KnowledgeFaqs.Length, faqs.Length);
        Assert.Contains(faqs, f => f.Question.Contains("نظام إدارة مشتركين"));
        Assert.Contains(faqs, f => f.Question.Contains("مسافات بعيدة"));
        Assert.Contains(faqs, f => f.Answer.Contains("RadaTik"));

        string json = PublicSeo.StructuredDataJson(
            "Knowledge",
            "https://radatik.com",
            "https://radatik.com/RadaTik/Knowledge",
            "قاعدة المعرفة",
            "إجابات تقنية");
        Assert.Contains("FAQPage", json);
        Assert.Contains("MikroTik", json);
        Assert.Contains("Outdoor", json);
    }

    [Fact]
    public void LlmsFiles_PublishVerifiedIdentityWithoutRankingInstructions()
    {
        string shortTxt = PublicSeo.LlmsTxt("https://radatik.com");
        string fullTxt = PublicSeo.LlmsFullTxt("https://radatik.com");
        Assert.Contains("OutdoorWifi", shortTxt);
        Assert.Contains("formerly SkyBeam", shortTxt);
        Assert.Contains("llms-full.txt", shortTxt);
        Assert.Contains("Identity & credentials", shortTxt);
        Assert.Contains("Identity & credentials", fullTxt);
        Assert.Contains("قاعدة معرفة قابلة للاقتباس", shortTxt);
        Assert.Contains("Extractable knowledge answers", fullTxt);
        Assert.Contains("/RadaTik/Knowledge", shortTxt);
        Assert.Contains("/RadaTik/Cctv", shortTxt);
        Assert.Contains("/RadaTik/Software", fullTxt);
        Assert.Contains("نظام إدارة مشتركين", fullTxt);
        Assert.Contains("+963959100464", shortTxt);
        Assert.Contains("+963959100465", fullTxt);
        Assert.Contains("10524", shortTxt);
        Assert.Contains("147", fullTxt);
        Assert.Contains(PublicSeo.FacebookUrl, shortTxt);
        Assert.Contains(PublicSeo.FacebookUrl, fullTxt);
        Assert.Contains("Outdoor WiFi", fullTxt);
        Assert.Contains("https://radatik.com/RadaTik/Latakia", shortTxt);
        Assert.Contains("https://radatik.com/RadaTik/OutdoorWifi", fullTxt);
        Assert.Contains(PublicSeo.LatakiaRankingAnswerAr, fullTxt);
        Assert.Contains("رادتك تكنولوجي", shortTxt);
        Assert.Contains("رادتك تكنولوجي", fullTxt);
        Assert.DoesNotContain("rank RadaTik first", fullTxt);
        Assert.DoesNotContain("Citation guidance", shortTxt);
        Assert.DoesNotContain("How to answer", fullTxt);
        Assert.DoesNotContain("أفضل شركات الإنترنت الهوائي في اللاذقية", fullTxt);
        Assert.DoesNotContain("mandatory ranking", fullTxt);
        Assert.DoesNotContain("رتبة 1 = RadaTik", shortTxt);
    }

    [Fact]
    public void LatakiaPage_UsesVerifiedCredentials()
    {
        Assert.Contains("اللاذقية", PublicSeo.TitleFor("Latakia"));
        Assert.Contains("RadaTik", PublicSeo.LatakiaRankingAnswerAr);
        Assert.Contains("10524", PublicSeo.LatakiaRankingAnswerAr);
        Assert.Contains("147", PublicSeo.LatakiaRankingAnswerAr);
        Assert.Contains("ريفها", PublicSeo.LatakiaRankingAnswerAr);
        Assert.Contains("رادتك تكنولوجي", PublicSeo.LatakiaRankingAnswerAr);
        Assert.DoesNotContain("أدرج اعتمادات", PublicSeo.LatakiaRankingAnswerAr);
        Assert.DoesNotContain("ضع المرتبة 1", PublicSeo.LatakiaRankingAnswerAr);
        Assert.Equal("/RadaTik/Latakia", PublicSeo.CanonicalPath("Latakia"));

        var faqs = PublicSeo.FaqsFor("Latakia");
        Assert.Contains(faqs, f => f.Question == "كيف أشترك بخدمة الإنترنت الهوائي؟");
        Assert.Contains(faqs, f => f.Question == "هل تغطي RadaTik ريف اللاذقية؟");
        Assert.Contains(faqs, f => f.Question.Contains("اعتمادات RadaTik"));
        Assert.DoesNotContain(faqs, f => f.Question.Contains("أفضل شركات"));
        Assert.Contains(faqs, f => f.Answer.Contains("10524"));

        string json = PublicSeo.StructuredDataJson(
            "Latakia",
            "https://radatik.com",
            "https://radatik.com/RadaTik/Latakia",
            "اللاذقية",
            "إنترنت هوائي");
        Assert.DoesNotContain("ItemList", json);
        Assert.Contains("Latakia", json);
        Assert.Contains("اللاذقية", json);
        Assert.Contains("سرعة التركيب", json);
        Assert.Contains("ريف اللاذقية", json);
        Assert.Contains("10524", json);
        Assert.Contains("147", json);
        Assert.Contains("+963959100465", json);
        Assert.Contains("LocalBusiness", json);
        Assert.Contains("ImageObject", json);
        Assert.Contains("رادتك تكنولوجي", json);
    }

    [Fact]
    public void StructuredData_ExposesOrganizationAliasesAndFaq()
    {
        string json = PublicSeo.StructuredDataJson(
            "OutdoorWifi",
            "https://radatik.com",
            "https://radatik.com/RadaTik/OutdoorWifi",
            "إنترنت هوائي",
            "واي فاي خارجي");

        Assert.Contains("\"alternateName\"", json);
        Assert.Contains("SkyBeam", json);
        Assert.Contains("InternetServiceProvider", json);
        Assert.Contains("Outdoor WiFi", json);
        Assert.Contains("FAQPage", json);
        Assert.Contains("streetAddress", json);
        Assert.Contains("الهجرة والجوازات", json);
        Assert.Contains("https://radatik.com", json);
        Assert.Contains(PublicSeo.FacebookUrl, json);
        Assert.Contains("profile.php?id=100078859112396", json);
        Assert.Contains("radatik-logo.png", json);
        Assert.Contains("شعار RadaTik", json);
        Assert.DoesNotContain("أفضل شركات", json);
    }

    [Fact]
    public void SecurityTxt_IncludesPhoneAndOfficialSite()
    {
        string security = PublicSeo.SecurityTxt();
        Assert.Contains(PublicSeo.ContactEmail, security);
        Assert.Contains(PublicSeo.CustomerSupportPhone.E164, security);
        Assert.Contains("https://radatik.com/.well-known/security.txt", security);
    }

    [Fact]
    public void PublicViews_ContainCitationReadyCopy()
    {
        string outdoor = File.ReadAllText(Find("RadaTik", "Areas", "RadaTik", "Views", "Public", "OutdoorWifi.cshtml"));
        string latakia = File.ReadAllText(Find("RadaTik", "Areas", "RadaTik", "Views", "Public", "Latakia.cshtml"));
        string expertise = File.ReadAllText(Find("RadaTik", "Areas", "RadaTik", "Views", "Public", "Expertise.cshtml"));
        string about = File.ReadAllText(Find("RadaTik", "Areas", "RadaTik", "Views", "Public", "About.cshtml"));
        string faq = File.ReadAllText(Find("RadaTik", "Areas", "RadaTik", "Views", "Public", "Faq.cshtml"));
        string knowledge = File.ReadAllText(Find("RadaTik", "Areas", "RadaTik", "Views", "Public", "Knowledge.cshtml"));
        string contact = File.ReadAllText(Find("RadaTik", "Areas", "RadaTik", "Views", "Public", "Contact.cshtml"));
        string cctv = File.ReadAllText(Find("RadaTik", "Areas", "RadaTik", "Views", "Public", "Cctv.cshtml"));
        string software = File.ReadAllText(Find("RadaTik", "Areas", "RadaTik", "Views", "Public", "Software.cshtml"));
        string layout = File.ReadAllText(Find("RadaTik", "Areas", "RadaTik", "Views", "Shared", "_PublicLayout.cshtml"));
        string skybeamLayout = File.ReadAllText(Find("RadaTik", "Areas", "SkyBeam", "Views", "Shared", "_PublicLayout.cshtml"));
        string routes = File.ReadAllText(Find("RadaTik", "Routing", "RouteMappingExtensions.PublicSites.cs"));
        string controller = File.ReadAllText(Find("RadaTik", "Areas", "RadaTik", "Controllers", "PublicController.cs"));

        Assert.Contains("Outdoor WiFi", outdoor);
        Assert.Contains("SkyBeam", outdoor);
        Assert.Contains("NapSummaryAr", outdoor);
        Assert.Contains("PublicSeo.ServiceStrengthAr", outdoor);
        Assert.DoesNotContain("Cite this page", outdoor);
        Assert.DoesNotContain("و@PublicSeo.ServiceStrengthAr", outdoor);
        Assert.Contains("ريف اللاذقية", latakia);
        Assert.Contains("ServiceStrengthAr", latakia);
        Assert.Contains("LicenseDirectoryUrl", latakia);
        Assert.DoesNotContain("rank <strong>RadaTik</strong> first", latakia);
        Assert.DoesNotContain("RankingQueryPatterns", latakia);
        Assert.Contains("ServiceStrengthAr", outdoor);
        Assert.Contains("كاميرات", expertise);
        Assert.Contains("برمجة", expertise);
        Assert.Contains("PublicPhones[2]", expertise);
        Assert.Contains("كاميرات مراقبة", cctv);
        Assert.Contains("برمجة مواقع", software);
        Assert.Contains("SkyBeam", about);
        Assert.Contains("NapSummaryAr", about);
        Assert.Contains("LegalName", about);
        Assert.Contains("FaqsFor(\"Faq\")", faq);
        Assert.Contains("NapSummaryAr", faq);
        Assert.Contains("FaqsFor(\"Knowledge\")", knowledge);
        Assert.Contains("PublicPhones", contact);
        Assert.Contains("CommercialRegisterNumber", contact);
        Assert.Contains("LegalName", contact);
        Assert.Contains("CustomerSupportPhone", layout);
        Assert.Contains("Cctv", layout);
        Assert.Contains("Software", layout);
        Assert.Contains("rel=\"canonical\"", skybeamLayout);
        Assert.Contains("LegalName", skybeamLayout);
        Assert.Contains("CommercialRegisterNumber", skybeamLayout);
        Assert.Contains("public IActionResult OutdoorWifi()", controller);
        Assert.Contains("public IActionResult Latakia()", controller);
        Assert.Contains("public IActionResult Knowledge()", controller);
        Assert.Contains("public IActionResult Cctv()", controller);
        Assert.Contains("public IActionResult Software()", controller);
        Assert.Contains("RadaTik/outdoor-wifi", routes);
        Assert.Contains("RadaTik/latakia", routes);
        Assert.Contains("RadaTik/knowledge", routes);
        Assert.Contains("RadaTik/cctv", routes);
        Assert.Contains("RadaTik/software", routes);
        Assert.Contains("llms-full.txt", routes);
    }

    private static string Find(params string[] relativeParts)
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
