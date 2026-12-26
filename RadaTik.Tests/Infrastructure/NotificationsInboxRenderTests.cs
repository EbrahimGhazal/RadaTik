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
using Xunit;

namespace RadaTik.Tests.Infrastructure;

public sealed class NotificationsInboxRenderTests : IClassFixture<NotificationsInboxRenderFactory>
{
    private readonly NotificationsInboxRenderFactory _factory;

    public NotificationsInboxRenderTests(NotificationsInboxRenderFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task NetworkAdmin_NotificationsIndex_PagesAndKeepsSortControls()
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
            ["UserName"] = NotificationsInboxRenderFactory.UserName,
            ["Password"] = NotificationsInboxRenderFactory.Password,
            ["__RequestVerificationToken"] = ExtractToken(loginHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, loginPost.StatusCode);

        HttpResponseMessage defaultPage = await client.GetAsync("/networkManager/notifications?unreadOnly=true");
        string defaultHtml = await defaultPage.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, defaultPage.StatusCode);
        Assert.Contains("عدد السجلات", defaultHtml);
        Assert.Contains("name=\"pageSize\"", defaultHtml);
        Assert.Contains("الأحدث أولاً", defaultHtml);
        Assert.Contains("حسب النوع", defaultHtml);
        Assert.Contains("يُعرض 1–25 من 30", defaultHtml);
        Assert.Contains("التالي", defaultHtml);
        Assert.Contains("تحديد الصفحة", defaultHtml);
        Assert.Contains("name=\"q\"", defaultHtml);
        Assert.Contains("ntf-chips--when", defaultHtml);
        Assert.Contains("when=today", defaultHtml);
        Assert.Contains("when=7d", defaultHtml);
        Assert.Contains("ntf-inbox--compact", defaultHtml);
        Assert.Equal(25, CountItems(defaultHtml));
        Assert.Contains("/networkManager/notifications/30", defaultHtml);
        Assert.Contains("returnUrl=", defaultHtml);
        Assert.DoesNotContain("/networkManager/notifications/5\"", defaultHtml);

        HttpResponseMessage searchPage = await client.GetAsync("/networkManager/notifications?unreadOnly=true&q=رسالة%2017");
        string searchHtml = await searchPage.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, searchPage.StatusCode);
        Assert.Contains("/networkManager/notifications/17", searchHtml);
        Assert.DoesNotContain("/networkManager/notifications/16\"", searchHtml);
        Assert.Equal(1, CountItems(searchHtml));

        HttpResponseMessage secondPage = await client.GetAsync("/networkManager/notifications?unreadOnly=true&page=2&pageSize=5&sort=newest");
        string secondHtml = await secondPage.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, secondPage.StatusCode);
        Assert.Contains("يُعرض 6–10 من 30", secondHtml);
        Assert.Contains("صفحة 2 من 6", secondHtml);
        Assert.Equal(5, CountItems(secondHtml));
        Assert.Contains("/networkManager/notifications/25", secondHtml);
        Assert.Contains("/networkManager/notifications/21", secondHtml);
        Assert.DoesNotContain("/networkManager/notifications/30", secondHtml);
        Assert.DoesNotContain("/networkManager/notifications/20", secondHtml);

        HttpResponseMessage allPage = await client.GetAsync("/networkManager/notifications?unreadOnly=true&pageSize=0");
        string allHtml = await allPage.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, allPage.StatusCode);
        Assert.Contains("يُعرض كل السجلات المطابقة (30)", allHtml);
        Assert.Equal(30, CountItems(allHtml));
        Assert.Contains("/networkManager/notifications/1", allHtml);
        Assert.DoesNotContain("aria-label=\"ترقيم التنبيهات\"", allHtml);
    }

    private static int CountItems(string html) =>
        Regex.Matches(html, "class=\"ntf-item ").Count;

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

public sealed class NotificationsInboxRenderFactory : WebApplicationFactory<RadaTik.Program>
{
    public const string UserName = "notifications.inbox.admin";
    public const string Password = "Admin@Test123!";
    private readonly string _dbName = "NotificationsInboxRender_" + Guid.NewGuid().ToString("N");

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

        if (!await roles.RoleExistsAsync(RoleNames.NetworkAdministrator))
        {
            await roles.CreateAsync(new IdentityRole(RoleNames.NetworkAdministrator));
        }

        if (await users.FindByNameAsync(UserName) != null)
        {
            return;
        }

        Network network = new() { Name = "شبكة صندوق التنبيهات" };
        db.Networks.Add(network);
        await db.SaveChangesAsync();

        ApplicationUser admin = new()
        {
            UserName = UserName,
            Email = "notifications.inbox.admin@radatik.local",
            EmailConfirmed = true,
            FullName = "مدير التنبيهات",
            IsActive = true,
            MustChangePassword = false,
            NetworkId = network.Id
        };
        IdentityResult created = await users.CreateAsync(admin, Password);
        Assert.True(created.Succeeded, string.Join(", ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(admin, RoleNames.NetworkAdministrator);

        DateTime start = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        db.UserNotifications.AddRange(Enumerable.Range(1, 30).Select(id => new UserNotification
        {
            Key = $"inbox-page-{id}",
            UserId = admin.Id,
            NetworkId = network.Id,
            Type = id % 2 == 0 ? NotificationType.ClientTopUpSubmitted : NotificationType.MaintenanceRequestSubmitted,
            Title = $"تنبيه {id}",
            Message = $"رسالة {id}",
            IsRead = false,
            CreatedAt = start.AddMinutes(id)
        }));
        await db.SaveChangesAsync();
    }
}
