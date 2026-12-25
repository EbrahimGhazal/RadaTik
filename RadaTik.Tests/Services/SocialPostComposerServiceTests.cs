using Microsoft.AspNetCore.Hosting;
using Moq;
using RadaTik.Models;
using RadaTik.Services.CustomerService;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class SocialPostComposerServiceTests
{
    [Fact]
    public async Task Compose_SquareLight_WritesNonEmptyPng()
    {
        string webRoot = CreateTempWebRoot();
        try
        {
            Mock<IWebHostEnvironment> env = new();
            env.SetupGet(e => e.WebRootPath).Returns(webRoot);

            SocialPostComposerService sut = new(env.Object);
            SocialPostComposeResult result = await sut.ComposeAsync(new SocialPostComposeRequest
            {
                NetworkId = 42,
                CompanyName = "شركة تجريبية",
                Headline = "إنترنت سريع لكل بيت",
                Subheadline = "#راداتيك",
                Format = SocialPostFormat.Square1080,
                Theme = SocialPostTheme.Light
            });

            Assert.StartsWith("/uploads/social-posts/42/", result.ImageRelativePath);
            Assert.True(File.Exists(result.AbsolutePath));
            Assert.True(new FileInfo(result.AbsolutePath).Length > 1000);
            Assert.Equal(1080, result.Width);
            Assert.Equal(1080, result.Height);
        }
        finally
        {
            TryDeleteDir(webRoot);
        }
    }

    [Fact]
    public void DefaultAllowedActions_SocialMedia_IncludesCreateSocialPost()
    {
        CustomerServiceAiAllowedActions social =
            CustomerServiceIntentRouter.DefaultAllowedActions(CustomerServiceAiAgentRole.SocialMedia);
        CustomerServiceAiAllowedActions ads =
            CustomerServiceIntentRouter.DefaultAllowedActions(CustomerServiceAiAgentRole.Advertising);
        CustomerServiceAiAllowedActions reception =
            CustomerServiceIntentRouter.DefaultAllowedActions(CustomerServiceAiAgentRole.Reception);

        Assert.True(social.HasFlag(CustomerServiceAiAllowedActions.CreateSocialPost));
        Assert.True(ads.HasFlag(CustomerServiceAiAllowedActions.CreateSocialPost));
        Assert.False(reception.HasFlag(CustomerServiceAiAllowedActions.CreateSocialPost));
    }

    [Theory]
    [InlineData(CustomerServiceAiAllowedActions.Reply | CustomerServiceAiAllowedActions.Handoff, false)]
    [InlineData(
        CustomerServiceAiAllowedActions.Reply
        | CustomerServiceAiAllowedActions.Handoff
        | CustomerServiceAiAllowedActions.CreateSocialPost,
        true)]
    public void CreateSocialPost_RequiresFlag(CustomerServiceAiAllowedActions allowed, bool expected)
    {
        Assert.Equal(expected, allowed.HasFlag(CustomerServiceAiAllowedActions.CreateSocialPost));
    }

    private static string CreateTempWebRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "radatik-social-" + Guid.NewGuid().ToString("N"));
        string brand = Path.Combine(root, "brand", "social");
        string fonts = Path.Combine(root, "fonts");
        Directory.CreateDirectory(brand);
        Directory.CreateDirectory(fonts);

        string repoBrand = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "RadaTik", "wwwroot", "brand", "social"));
        string repoFonts = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "RadaTik", "wwwroot", "fonts"));

        string square = Path.Combine(repoBrand, "square-1080-light.png");
        string destSquare = Path.Combine(brand, "square-1080-light.png");
        if (File.Exists(square))
        {
            File.Copy(square, destSquare);
        }
        else
        {
            // PNG 1x1 شفاف كاحتياط — الـ composer يعيد التحجيم
            File.WriteAllBytes(destSquare, Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO5W2/sAAAAASUVORK5CYII="));
        }

        string fontSrc = Path.Combine(repoFonts, "NotoSansArabic-Regular.ttf");
        if (File.Exists(fontSrc))
        {
            File.Copy(fontSrc, Path.Combine(fonts, "NotoSansArabic-Regular.ttf"));
        }

        string logo = Path.Combine(repoBrand, "fallback-logo-light.png");
        if (File.Exists(logo))
        {
            File.Copy(logo, Path.Combine(brand, "fallback-logo-light.png"));
        }

        return root;
    }

    private static void TryDeleteDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // ignore cleanup races on Windows
        }
    }
}
