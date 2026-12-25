using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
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

public sealed class EmployeeSharedViewsRenderTests : IClassFixture<EmployeeSharedViewsRenderFactory>
{
    private readonly EmployeeSharedViewsRenderFactory _factory;

    public EmployeeSharedViewsRenderTests(EmployeeSharedViewsRenderFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/employee/Clients")]
    [InlineData("/employee/Clients/ExpiredAccounts")]
    [InlineData("/employee/Clients/ExpiringIn7Days")]
    [InlineData("/employee/RequestsManagement")]
    [InlineData("/employee/Receiver")]
    [InlineData("/employee/Sector")]
    public async Task EmployeeSharedPages_RenderAdminTemplateInsideEmployeeChrome(string path)
    {
        await _factory.SeedAsync();
        HttpClient client = await LoginAsync();

        HttpResponseMessage page = await client.GetAsync(path);
        string html = await page.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("/areas/CompanyEmployee/css/area.css", html);
        Assert.Contains("/css/cascade-vendor-bootstrap.css", html);
        Assert.DoesNotContain("cdn.jsdelivr.net/npm/bootstrap@5.3.8/dist/css/bootstrap.rtl.min.css", html);
        Assert.Contains("/employee/RequestsManagement", html);
        Assert.DoesNotContain("/areas/CompanyAdmin/css/area.css", html);
        Assert.DoesNotContain("/networkManager/Clients", html);
        Assert.DoesNotContain("/networkManager/Receiver", html);
        Assert.DoesNotContain("/networkManager/Sector", html);
        Assert.DoesNotContain("/networkManager/RequestsManagement", html);
    }

    [Fact]
    public async Task EmployeeClientDetailsAndEdit_StayOnEmployeeRoutes()
    {
        await _factory.SeedAsync();
        HttpClient client = await LoginAsync();

        HttpResponseMessage details = await client.GetAsync("/employee/Clients/Details/" + _factory.ClientId);
        string detailsHtml = await details.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        Assert.Contains("/areas/CompanyEmployee/css/area.css", detailsHtml);
        Assert.Contains("shared.subscriber", detailsHtml);
        Assert.DoesNotContain("client-pw-vault", detailsHtml);
        Match editHref = Regex.Match(detailsHtml, @"href=""([^""]+)""[^>]*>\s*<i class=""fas fa-edit""");
        Assert.True(editHref.Success, "Edit link was not found.");
        Assert.StartsWith("/employee/Clients/Edit/", editHref.Groups[1].Value);
        Assert.DoesNotContain("/networkManager/Clients", detailsHtml);

        HttpResponseMessage edit = await client.GetAsync("/employee/Clients/Edit/" + _factory.ClientId);
        string editHtml = await edit.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Contains("لا يمكن للموظف تعديل بيانات المايكروتك", editHtml);
        Assert.Contains("/areas/CompanyEmployee/css/area.css", editHtml);
    }

    [Fact]
    public void EmployeeAmbientArea_GeneratesEmployeeClientPaths()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        LinkGenerator links = scope.ServiceProvider.GetRequiredService<LinkGenerator>();
        DefaultHttpContext http = new();
        http.Request.RouteValues["area"] = "CompanyEmployee";
        http.Request.RouteValues["controller"] = "Clients";
        http.Request.RouteValues["action"] = "Details";

        string? ambient = links.GetPathByAction(http, "Edit", "Clients", new { id = 1 });
        string? explicitArea = links.GetPathByAction(http, "Edit", "Clients", new { area = "CompanyEmployee", id = 1 });

        Assert.Equal("/employee/Clients/Edit/1", explicitArea);
        Assert.Equal("/employee/Clients/Edit/1", ambient);
    }

    [Fact]
    public async Task NetworkAdminSharedPages_KeepAdminChrome()
    {
        await _factory.SeedAsync();
        HttpClient client = await LoginAsync(EmployeeSharedViewsRenderFactory.AdminUserName);

        HttpResponseMessage page = await client.GetAsync("/networkManager/Clients/Details/" + _factory.ClientId);
        string html = await page.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("/areas/CompanyAdmin/css/area.css", html);
        Assert.Contains("/css/cascade-vendor-bootstrap.css", html);
        Assert.DoesNotContain("cdn.jsdelivr.net/npm/bootstrap@5.3.8/dist/css/bootstrap.rtl.min.css", html);
        Assert.Contains("client-pw-vault", html);
    }

    private async Task<HttpClient> LoginAsync(string? userName = null)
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
            ["UserName"] = userName ?? EmployeeSharedViewsRenderFactory.EmployeeUserName,
            ["Password"] = EmployeeSharedViewsRenderFactory.Password,
            ["__RequestVerificationToken"] = ExtractToken(loginHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, loginPost.StatusCode);
        return client;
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

public sealed class EmployeeSharedViewsRenderFactory : WebApplicationFactory<RadaTik.Program>
{
    public const string AdminUserName = "shared.views.admin";
    public const string EmployeeUserName = "shared.views.employee";
    public const string Password = "Admin@Test123!";
    public int ClientId { get; private set; }
    private readonly string _dbName = "EmployeeSharedViews_" + Guid.NewGuid().ToString("N");
    private bool _seeded;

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
        if (_seeded)
        {
            return;
        }

        using IServiceScope scope = Services.CreateScope();
        RoleManager<IdentityRole> roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        foreach (string role in new[] { RoleNames.NetworkAdministrator, RoleNames.CompanyEmployee })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                await roles.CreateAsync(new IdentityRole(role));
            }
        }

        Network network = new() { Name = "شبكة التوحيد" };
        db.Networks.Add(network);
        await db.SaveChangesAsync();

        MikroTikServer server = new()
        {
            Name = "سيرفر التوحيد",
            Host = "10.0.0.9",
            User = "api",
            Pass = "pwd",
            NetworkId = network.Id
        };
        db.MikroTikServers.Add(server);
        await db.SaveChangesAsync();

        Sector sector = new()
        {
            Name = "قطاع التوحيد",
            Latitude = 35.5,
            Longitude = 35.8,
            Direction = 90,
            CoverageAngle = 60,
            CoverageRange = 5,
            IPAddress = "10.1.1.1",
            NetworkMask = "255.255.255.0",
            NetworkId = network.Id,
            MikroTikServerId = server.Id,
            IsActive = true
        };
        db.Sectors.Add(sector);
        await db.SaveChangesAsync();

        Receiver receiver = new()
        {
            Name = "لاقط التوحيد",
            Latitude = 35.51,
            Longitude = 35.81,
            IPAddress = "10.1.1.2",
            NetworkMask = "255.255.255.0",
            SectorId = sector.Id,
            NetworkId = network.Id,
            IsActive = true
        };
        db.Receivers.Add(receiver);
        await db.SaveChangesAsync();

        Profile profile = new()
        {
            Name = "4Mbps",
            NetworkId = network.Id,
            MikroTikServerId = server.Id,
            DownloadSpeed = 4,
            UploadSpeed = 4
        };
        db.Profiles.Add(profile);
        await db.SaveChangesAsync();

        Client subscriber = new()
        {
            Name = "مشترك التوحيد",
            UserName = "shared.subscriber",
            Password = "pwd",
            SID = "1234567890",
            PhoneNumber = "0999999998",
            ProfileId = profile.Id,
            ProfileName = profile.Name,
            NetworkId = network.Id,
            MikroTikServerId = server.Id,
            ReceiverId = receiver.Id,
            IsActive = true,
            CreatedDate = DateTime.UtcNow,
            AccountExpirationDate = DateTime.UtcNow.AddDays(5)
        };
        db.Clients.Add(subscriber);
        await db.SaveChangesAsync();
        ClientId = subscriber.Id;

        await CreateUserAsync(users, AdminUserName, "مدير التوحيد", network.Id, RoleNames.NetworkAdministrator);
        ApplicationUser employee = await CreateUserAsync(users, EmployeeUserName, "موظف التوحيد", network.Id, RoleNames.CompanyEmployee);

        string[] permissionKeys =
        [
            "Clients.View", "Clients.Edit", "Clients.Create",
            "Requests.View",
            "Receivers.View", "Receivers.Create", "Receivers.Edit",
            "Sectors.View", "Sectors.Create", "Sectors.Edit"
        ];
        foreach (string key in permissionKeys)
        {
            Permission permission = new() { Key = key, DisplayName = key };
            db.Permissions.Add(permission);
            await db.SaveChangesAsync();
            db.UserPermissions.Add(new UserPermission { UserId = employee.Id, PermissionId = permission.Id });
        }

        await db.SaveChangesAsync();
        _seeded = true;
    }

    private static async Task<ApplicationUser> CreateUserAsync(
        UserManager<ApplicationUser> users,
        string userName,
        string fullName,
        int networkId,
        string role)
    {
        ApplicationUser user = new()
        {
            UserName = userName,
            Email = userName + "@radatik.local",
            EmailConfirmed = true,
            FullName = fullName,
            IsActive = true,
            MustChangePassword = false,
            NetworkId = networkId
        };
        IdentityResult created = await users.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join(", ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, role);
        return user;
    }
}
