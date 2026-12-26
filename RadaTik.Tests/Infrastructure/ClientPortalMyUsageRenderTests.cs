using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Traffic;
using Xunit;

namespace RadaTik.Tests.Infrastructure;

public sealed class ClientPortalMyUsageRenderTests : IClassFixture<ClientPortalMyUsageRenderFactory>
{
    private readonly ClientPortalMyUsageRenderFactory _factory;

    public ClientPortalMyUsageRenderTests(ClientPortalMyUsageRenderFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Client_MyUsage_RendersHeroDailyChartAndMonthCards()
    {
        await _factory.SeedAsync();
        HttpClient client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        HttpResponseMessage loginGet = await client.GetAsync("/Account/login");
        string loginHtml = await loginGet.Content.ReadAsStringAsync();
        HttpResponseMessage loginPost = await client.PostAsync("/Account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = ClientPortalMyUsageRenderFactory.UserName,
            ["Password"] = ClientPortalMyUsageRenderFactory.Password,
            ["__RequestVerificationToken"] = ExtractToken(loginHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, loginPost.StatusCode);

        HttpResponseMessage page = await client.GetAsync("/clientPortal/MyUsage");
        string html = System.Net.WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("usage-hero", html);
        Assert.Contains("هذا الشهر", html);
        Assert.Contains("أيام هذا الشهر", html);
        Assert.Contains("client-usage-daily-chart", html);
        Assert.Contains("سجل الأشهر", html);
        Assert.Contains("usage-month", html);
        Assert.Contains("client-portal-usage.css", html);
        Assert.Contains("3 ج.ب", html);
        Assert.Contains("420 م.ب", html);
        Assert.DoesNotContain("client-usage-table", html);
    }

    private static string ExtractToken(string html)
    {
        Match match = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        if (!match.Success)
        {
            match = Regex.Match(html, @"value=""([^""]+)""[^>]*name=""__RequestVerificationToken""");
        }

        Assert.True(match.Success, "Anti-forgery token was not found.");
        return match.Groups[1].Value;
    }
}

public sealed class ClientPortalMyUsageRenderFactory : WebApplicationFactory<RadaTik.Program>
{
    public const string UserName = "usage.subscriber";
    public const string Password = "Client@Test123!";
    private readonly string _dbName = "ClientPortalMyUsageRender_" + Guid.NewGuid().ToString("N");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("RadaTik:InsecureHttp", "true");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();
            services.AddDbContext<ApplicationDbContext>(options => options.UseInMemoryDatabase(_dbName));
        });
    }

    public async Task SeedAsync()
    {
        using IServiceScope scope = Services.CreateScope();
        RoleManager<IdentityRole> roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        if (!await roles.RoleExistsAsync(RoleNames.Client))
        {
            await roles.CreateAsync(new IdentityRole(RoleNames.Client));
        }

        if (await users.FindByNameAsync(UserName) != null)
        {
            return;
        }

        Network network = new() { Name = "شبكة الاستهلاك" };
        db.Networks.Add(network);
        await db.SaveChangesAsync();

        MikroTikServer server = new()
        {
            Name = "سيرفر الاستهلاك",
            Host = "10.0.0.9",
            User = "api",
            Pass = "pwd",
            NetworkId = network.Id,
            IsActive = true
        };
        db.MikroTikServers.Add(server);
        await db.SaveChangesAsync();

        Profile profile = new()
        {
            Name = "8Mbps",
            NetworkId = network.Id,
            MikroTikServerId = server.Id,
            DownloadSpeed = 8,
            UploadSpeed = 2,
            IsActive = true,
            IsVisibleToSubscriber = true
        };
        db.Profiles.Add(profile);
        await db.SaveChangesAsync();

        Client subscriber = new()
        {
            Name = "مشترك الاستهلاك",
            UserName = UserName,
            Password = "pwd",
            SID = "2234567890",
            PhoneNumber = "0988888888",
            ProfileId = profile.Id,
            ProfileName = profile.Name,
            NetworkId = network.Id,
            MikroTikServerId = server.Id,
            IsActive = true,
            CreatedDate = DateTime.UtcNow
        };
        db.Clients.Add(subscriber);
        await db.SaveChangesAsync();

        DateTime utcNow = DateTime.UtcNow;
        string monthKey = ClientMonthlyDownloadPolicy.GetMonthKey(utcNow);
        string dayKey = ClientMonthlyDownloadPolicy.GetDayKey(utcNow);
        db.ClientMonthlyDownloadUsages.Add(new ClientMonthlyDownloadUsage
        {
            ClientId = subscriber.Id,
            Client = subscriber,
            MonthKey = monthKey,
            DownloadBytes = 3L * 1024 * 1024 * 1024,
            LastObservedAtUtc = utcNow,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow
        });
        db.ClientDailyDownloadUsages.Add(new ClientDailyDownloadUsage
        {
            ClientId = subscriber.Id,
            Client = subscriber,
            DayKey = dayKey,
            DownloadBytes = 420L * 1024 * 1024,
            LastObservedAtUtc = utcNow,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow
        });
        db.ClientMembershipContractAcceptances.Add(new ClientMembershipContractAcceptance
        {
            ClientId = subscriber.Id,
            NetworkId = network.Id,
            ContractTitle = "عقد",
            ContractBodyHtmlSnapshot = "<p>عقد</p>",
            TemplateBodyHash = "abc",
            SignerFullName = subscriber.Name,
            SignatureDataUrl = "data:image/png;base64,aaa",
            AcceptedAtUtc = utcNow
        });
        await db.SaveChangesAsync();

        ApplicationUser user = new()
        {
            UserName = UserName,
            Email = "usage.subscriber@radatik.local",
            EmailConfirmed = true,
            FullName = subscriber.Name,
            IsActive = true,
            MustChangePassword = false,
            ClientId = subscriber.Id,
            NetworkId = network.Id
        };
        IdentityResult created = await users.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join(", ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, RoleNames.Client);
    }
}
