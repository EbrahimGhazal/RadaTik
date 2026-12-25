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

public sealed class ClientsIndexRenderTests : IClassFixture<ClientsIndexRenderFactory>
{
    private readonly ClientsIndexRenderFactory _factory;

    public ClientsIndexRenderTests(ClientsIndexRenderFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task NetworkAdmin_ClientsIndex_RendersSplitPageAndStats()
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
            ["UserName"] = ClientsIndexRenderFactory.UserName,
            ["Password"] = ClientsIndexRenderFactory.Password,
            ["__RequestVerificationToken"] = ExtractToken(loginHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, loginPost.StatusCode);

        HttpResponseMessage page = await client.GetAsync("/networkManager/Clients");
        string html = await page.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("clientsOpsToolbar", html);
        Assert.Contains("clientsOpsSearchInput", html);
        Assert.Contains("data-total-count=\"1\"", html);
        Assert.Contains("list.subscriber", html);
        Assert.Contains("bulkTopUpModal", html);
        Assert.Contains("sys-hero-subtitle", html);
        Assert.DoesNotContain("حساب الإحصائيات في مرور واحد", html);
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

public sealed class ClientsIndexRenderFactory : WebApplicationFactory<RadaTik.Program>
{
    public const string UserName = "clients.index.admin";
    public const string Password = "Admin@Test123!";
    private readonly string _dbName = "ClientsIndexRender_" + Guid.NewGuid().ToString("N");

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

        Network network = new() { Name = "شبكة قائمة المشتركين" };
        db.Networks.Add(network);
        await db.SaveChangesAsync();

        MikroTikServer server = new()
        {
            Name = "سيرفر القائمة",
            Host = "10.0.0.8",
            User = "api",
            Pass = "pwd",
            NetworkId = network.Id
        };
        db.MikroTikServers.Add(server);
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

        db.Clients.Add(new Client
        {
            Name = "مشترك القائمة",
            UserName = "list.subscriber",
            Password = "pwd",
            SID = "1234567890",
            PhoneNumber = "0999999999",
            ProfileId = profile.Id,
            ProfileName = profile.Name,
            NetworkId = network.Id,
            MikroTikServerId = server.Id,
            IsActive = true,
            CreatedDate = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        ApplicationUser admin = new()
        {
            UserName = UserName,
            Email = "clients.index.admin@radatik.local",
            EmailConfirmed = true,
            FullName = "مدير القائمة",
            IsActive = true,
            MustChangePassword = false,
            NetworkId = network.Id
        };
        IdentityResult created = await users.CreateAsync(admin, Password);
        Assert.True(created.Succeeded, string.Join(", ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(admin, RoleNames.NetworkAdministrator);
    }
}
