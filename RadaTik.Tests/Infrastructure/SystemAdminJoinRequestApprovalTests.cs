using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Infrastructure;

public sealed class SystemAdminJoinRequestAppFactory : WebApplicationFactory<RadaTik.Program>
{
    private readonly string _dbName = "SystemAdminJoinRequests_" + Guid.NewGuid().ToString("N");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("RadaTik:InsecureHttp", "true");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();
            services.AddDbContext<ApplicationDbContext>(options =>
            {
                options.UseInMemoryDatabase(_dbName);
            });
        });
    }
}

public class SystemAdminJoinRequestApprovalTests : IClassFixture<SystemAdminJoinRequestAppFactory>
{
    private readonly SystemAdminJoinRequestAppFactory _factory;

    public SystemAdminJoinRequestApprovalTests(SystemAdminJoinRequestAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void Details_and_update_urls_stay_inside_system_admin_area()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        LinkGenerator linkGenerator = scope.ServiceProvider.GetRequiredService<LinkGenerator>();
        DefaultHttpContext http = new();
        http.Request.Path = "/systemAdmin/JoinRequests";
        http.Request.RouteValues["area"] = "SystemAdmin";
        http.Request.RouteValues["controller"] = "JoinRequests";
        http.Request.RouteValues["action"] = "Index";

        string? details = linkGenerator.GetPathByName(http, "systemAdmin-joinRequests", new { action = "Details", id = 1008 });
        string? update = linkGenerator.GetPathByName(http, "systemAdmin-joinRequests", new { action = "UpdateStatus" });
        string? stolen = linkGenerator.GetPathByAction(http, "Details", "JoinRequests", new { area = "SystemAdmin", id = 1008 });

        Assert.Equal("/systemAdmin/JoinRequests/Details/1008", details);
        Assert.Equal("/systemAdmin/JoinRequests/UpdateStatus", update);
        Assert.Equal("/JoinRequests/Details/1008?area=SystemAdmin", stolen);
    }

    [Fact]
    public async Task Approving_network_admin_request_from_system_admin_details_creates_account()
    {
        int requestId = await SeedPendingNetworkAdminRequestAsync();
        HttpClient client = await LoginAsSystemAdminAsync();

        HttpResponseMessage index = await client.GetAsync("/systemAdmin/JoinRequests");
        string indexHtml = await index.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, index.StatusCode);
        Assert.Contains($"/systemAdmin/JoinRequests/Details/{requestId}", indexHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($"/JoinRequests/Details/{requestId}?area=SystemAdmin", indexHtml, StringComparison.OrdinalIgnoreCase);

        HttpResponseMessage legacy = await client.GetAsync($"/JoinRequests/Details/{requestId}?area=SystemAdmin");
        Assert.Equal(HttpStatusCode.Redirect, legacy.StatusCode);
        Assert.Equal($"/systemAdmin/JoinRequests/Details/{requestId}", legacy.Headers.Location?.OriginalString);

        HttpResponseMessage details = await client.GetAsync($"/systemAdmin/JoinRequests/Details/{requestId}");
        string detailsHtml = await details.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        Assert.Contains("action=\"/systemAdmin/JoinRequests/UpdateStatus\"", detailsHtml, StringComparison.OrdinalIgnoreCase);

        string token = ExtractToken(detailsHtml);
        HttpResponseMessage approve = await client.PostAsync(
            "/systemAdmin/JoinRequests/UpdateStatus",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["id"] = requestId.ToString(),
                ["status"] = "3",
                ["adminNotes"] = "",
                ["__RequestVerificationToken"] = token
            }));

        Assert.Equal(HttpStatusCode.Redirect, approve.StatusCode);

        using IServiceScope scope = _factory.Services.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        JoinRequest? reloaded = await db.JoinRequests.AsNoTracking().FirstOrDefaultAsync(j => j.Id == requestId);
        Assert.Equal(JoinRequestStatus.Approved, reloaded?.Status);

        ApplicationUser? created = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>()
            .FindByEmailAsync("join.approve.1008@example.com");
        Assert.NotNull(created);
        Assert.Equal("joinapprove1008", created!.UserName);
    }

    private async Task<int> SeedPendingNetworkAdminRequestAsync()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();
        await SeedPricingAsync(db);
        await SeedSystemAdminAsync(scope.ServiceProvider);

        JoinRequest request = new()
        {
            RequestType = JoinRequestType.NetworkAdministrator,
            FullName = "شركة تجريبية",
            Email = "join.approve.1008@example.com",
            PhoneNumber = "0999001008",
            Notes = "اسم المستخدم المطلوب: joinapprove1008",
            RequestedPassword = "Join@Test123!",
            Status = JoinRequestStatus.Pending,
            CreatedDate = DateTime.UtcNow
        };
        db.JoinRequests.Add(request);
        await db.SaveChangesAsync();
        return request.Id;
    }

    private async Task<HttpClient> LoginAsSystemAdminAsync()
    {
        HttpClient client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        HttpResponseMessage loginGet = await client.GetAsync("/Account/login");
        string loginHtml = await loginGet.Content.ReadAsStringAsync();
        HttpResponseMessage loginPost = await client.PostAsync("/Account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = "sysadmin.join.approve",
            ["Password"] = "Admin@Test123!",
            ["__RequestVerificationToken"] = ExtractToken(loginHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, loginPost.StatusCode);
        return client;
    }

    private static async Task SeedSystemAdminAsync(IServiceProvider services)
    {
        RoleManager<IdentityRole> roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        UserManager<ApplicationUser> userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        foreach (string role in new[] { RoleNames.SystemAdministrator, RoleNames.NetworkAdministrator, RoleNames.CollectionPoint })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        if (await userManager.FindByNameAsync("sysadmin.join.approve") != null)
        {
            return;
        }

        ApplicationUser admin = new()
        {
            UserName = "sysadmin.join.approve",
            Email = "sysadmin.join.approve@radatik.local",
            EmailConfirmed = true,
            FullName = "System Admin",
            IsActive = true,
            MustChangePassword = false
        };
        IdentityResult created = await userManager.CreateAsync(admin, "Admin@Test123!");
        Assert.True(created.Succeeded, string.Join(", ", created.Errors.Select(e => e.Description)));
        await userManager.AddToRoleAsync(admin, RoleNames.SystemAdministrator);
    }

    private static async Task SeedPricingAsync(ApplicationDbContext db)
    {
        if (await db.FeaturePricings.AnyAsync())
        {
            return;
        }

        (string Key, PricingChargeUnit Unit)[] recurring =
        [
            (FeatureKeys.Networks, PricingChargeUnit.PerNetwork),
            (FeatureKeys.MikroTikServers, PricingChargeUnit.PerServer),
            (FeatureKeys.Sectors, PricingChargeUnit.PerSector),
            (FeatureKeys.Receivers, PricingChargeUnit.PerReceiver),
            (FeatureKeys.Clients, PricingChargeUnit.PerSubscriber),
            (FeatureKeys.Users, PricingChargeUnit.PerUser),
            (FeatureKeys.Profiles, PricingChargeUnit.PerSpeedProfile)
        ];

        foreach ((string key, PricingChargeUnit unit) in recurring)
        {
            db.FeaturePricings.Add(CreatePricing(key, unit, PricingBillingPeriod.OneTime, 1000m));
            db.FeaturePricings.Add(CreatePricing(key, unit, PricingBillingPeriod.Monthly, 500m));
        }

        db.FeaturePricings.Add(CreatePricing(FeatureKeys.ReportsExport, PricingChargeUnit.PerReport, PricingBillingPeriod.OneTime, 100m));
        db.FeaturePricings.Add(CreatePricing(FeatureKeys.ProfilePriceTax, PricingChargeUnit.Flat, PricingBillingPeriod.OneTime, 15m));
        await db.SaveChangesAsync();
    }

    private static FeaturePricing CreatePricing(
        string featureKey,
        PricingChargeUnit unit,
        PricingBillingPeriod period,
        decimal amount) => new()
    {
        FeatureKey = featureKey,
        ChargeUnit = unit,
        BillingPeriod = period,
        AmountSYP = amount,
        IsActive = true,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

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
