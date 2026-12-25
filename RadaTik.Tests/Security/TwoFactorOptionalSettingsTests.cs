using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Security;

public sealed class TwoFactorOptionalSettingsFactory : WebApplicationFactory<RadaTik.Program>
{
    private readonly string _dbName = "TwoFactorOptional_" + Guid.NewGuid().ToString("N");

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

public sealed class TwoFactorOptionalSettingsTests : IClassFixture<TwoFactorOptionalSettingsFactory>
{
    private const string UserName = "sysadmin.twofactor.optional";
    private const string Password = "Admin@Test123!";

    private readonly TwoFactorOptionalSettingsFactory _factory;

    public TwoFactorOptionalSettingsTests(TwoFactorOptionalSettingsFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void ProfilePages_ExposeOptionalTwoFactorControls()
    {
        string settings = File.ReadAllText(FindFile("RadaTik", "Views", "Shared", "Components", "TwoFactorSettings", "Default.cshtml"));
        Assert.Contains("تفعيل التحقق بخطوتين", settings);
        Assert.Contains("غير مفعّل افتراضياً", settings);
        Assert.Contains("تعطيل التحقق بخطوتين", settings);
        Assert.Contains("/Account/disableTwoFactor", settings);
        Assert.Contains("currentPassword", settings);

        string clientProfile = File.ReadAllText(FindFile("RadaTik", "Areas", "ClientPortal", "Views", "ClientPortal", "MyProfile.cshtml"));
        Assert.Contains("TwoFactorSettings", clientProfile);
    }

    [Fact]
    public async Task AccountOwner_CanEnableAndDisableTwoFactorFromSettings()
    {
        HttpClient client = CreateClient();
        await SeedSystemAdminAsync();
        await SeedPricingAsync();
        await LoginAsync(client);

        HttpResponseMessage profile = await client.GetAsync("/systemAdmin/Account/profile");
        string profileHtml = await profile.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        Assert.Contains("تفعيل التحقق بخطوتين", profileHtml);
        Assert.Contains("غير مفعّل", profileHtml);

        HttpResponseMessage enableGet = await client.GetAsync(
            "/Account/enableAuthenticator?returnUrl=" + Uri.EscapeDataString("/systemAdmin/Account/profile"));
        string enableHtml = await enableGet.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, enableGet.StatusCode);
        Assert.Contains("تفعيل والحفظ", enableHtml);

        string? authenticatorKey = await ReadAuthenticatorKeyAsync();
        Assert.False(string.IsNullOrWhiteSpace(authenticatorKey), "Authenticator key was not created.");
        string token = ComputeTotp(authenticatorKey!);
        HttpResponseMessage enablePost = await client.PostAsync("/Account/enableAuthenticator", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Code"] = token,
            ["ReturnUrl"] = "/systemAdmin/Account/profile",
            ["__RequestVerificationToken"] = ExtractToken(enableHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, enablePost.StatusCode);
        Assert.Equal("/systemAdmin/Account/profile", enablePost.Headers.Location?.OriginalString);
        Assert.True(await IsTwoFactorEnabledAsync());

        HttpResponseMessage enabledProfile = await client.GetAsync("/systemAdmin/Account/profile");
        string enabledHtml = await enabledProfile.Content.ReadAsStringAsync();
        Assert.Contains("تعطيل التحقق بخطوتين", enabledHtml);
        Assert.Contains("مفعّل", enabledHtml);

        HttpClient fresh = CreateClient();
        HttpResponseMessage loginGet = await fresh.GetAsync("/Account/login");
        string loginHtml = await loginGet.Content.ReadAsStringAsync();
        HttpResponseMessage loginPost = await fresh.PostAsync("/Account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = UserName,
            ["Password"] = Password,
            ["__RequestVerificationToken"] = ExtractToken(loginHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, loginPost.StatusCode);
        Assert.Contains("/Account/loginWith2fa", loginPost.Headers.Location?.OriginalString ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        HttpResponseMessage wrongPassword = await client.PostAsync("/Account/disableTwoFactor", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["currentPassword"] = "WrongPassword!1",
            ["returnUrl"] = "/systemAdmin/Account/profile",
            ["__RequestVerificationToken"] = ExtractToken(enabledHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, wrongPassword.StatusCode);
        Assert.True(await IsTwoFactorEnabledAsync());

        HttpResponseMessage profileAfterWrong = await client.GetAsync("/systemAdmin/Account/profile");
        string profileAfterWrongHtml = await profileAfterWrong.Content.ReadAsStringAsync();
        HttpResponseMessage disable = await client.PostAsync("/Account/disableTwoFactor", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["currentPassword"] = Password,
            ["returnUrl"] = "/systemAdmin/Account/profile",
            ["__RequestVerificationToken"] = ExtractToken(profileAfterWrongHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, disable.StatusCode);
        Assert.False(await IsTwoFactorEnabledAsync());

        HttpClient afterDisable = CreateClient();
        HttpResponseMessage loginAgainGet = await afterDisable.GetAsync("/Account/login");
        string loginAgainHtml = await loginAgainGet.Content.ReadAsStringAsync();
        HttpResponseMessage loginAgain = await afterDisable.PostAsync("/Account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = UserName,
            ["Password"] = Password,
            ["__RequestVerificationToken"] = ExtractToken(loginAgainHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, loginAgain.StatusCode);
        Assert.DoesNotContain("loginWith2fa", loginAgain.Headers.Location?.OriginalString ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    private HttpClient CreateClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    private async Task LoginAsync(HttpClient client)
    {
        HttpResponseMessage loginGet = await client.GetAsync("/Account/login");
        string loginHtml = await loginGet.Content.ReadAsStringAsync();
        HttpResponseMessage loginPost = await client.PostAsync("/Account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = UserName,
            ["Password"] = Password,
            ["__RequestVerificationToken"] = ExtractToken(loginHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, loginPost.StatusCode);
        Assert.DoesNotContain("loginWith2fa", loginPost.Headers.Location?.OriginalString ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    private async Task SeedSystemAdminAsync()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        RoleManager<IdentityRole> roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        UserManager<ApplicationUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!await roleManager.RoleExistsAsync(RoleNames.SystemAdministrator))
        {
            await roleManager.CreateAsync(new IdentityRole(RoleNames.SystemAdministrator));
        }

        ApplicationUser? existing = await userManager.FindByNameAsync(UserName);
        if (existing != null)
        {
            if (existing.TwoFactorEnabled)
            {
                await userManager.SetTwoFactorEnabledAsync(existing, false);
            }

            return;
        }

        ApplicationUser admin = new()
        {
            UserName = UserName,
            Email = UserName + "@radatik.local",
            EmailConfirmed = true,
            FullName = "Two Factor Admin",
            IsActive = true,
            MustChangePassword = false
        };
        IdentityResult created = await userManager.CreateAsync(admin, Password);
        Assert.True(created.Succeeded, string.Join(", ", created.Errors.Select(error => error.Description)));
        await userManager.AddToRoleAsync(admin, RoleNames.SystemAdministrator);
    }

    private async Task SeedPricingAsync()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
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

    private async Task<string?> ReadAuthenticatorKeyAsync()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        UserManager<ApplicationUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser user = (await userManager.FindByNameAsync(UserName))!;
        return await userManager.GetAuthenticatorKeyAsync(user);
    }

    private static string ComputeTotp(string base32Key)
    {
        byte[] key = Base32Decode(base32Key);
        long timestep = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        byte[] timestepBytes = BitConverter.GetBytes(timestep);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(timestepBytes);
        }

        using HMACSHA1 hmac = new(key);
        byte[] hash = hmac.ComputeHash(timestepBytes);
        int offset = hash[^1] & 0x0F;
        int binary =
            ((hash[offset] & 0x7F) << 24) |
            ((hash[offset + 1] & 0xFF) << 16) |
            ((hash[offset + 2] & 0xFF) << 8) |
            (hash[offset + 3] & 0xFF);
        return (binary % 1_000_000).ToString("D6");
    }

    private static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        string cleaned = input.Trim().TrimEnd('=').Replace(" ", string.Empty).ToUpperInvariant();
        List<byte> bytes = [];
        int buffer = 0;
        int bitsLeft = 0;
        foreach (char c in cleaned)
        {
            int value = alphabet.IndexOf(c);
            if (value < 0)
            {
                throw new FormatException("Invalid authenticator key.");
            }

            buffer = (buffer << 5) | value;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                bytes.Add((byte)((buffer >> (bitsLeft - 8)) & 0xFF));
                bitsLeft -= 8;
            }
        }

        return bytes.ToArray();
    }

    private async Task<bool> IsTwoFactorEnabledAsync()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        UserManager<ApplicationUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser user = (await userManager.FindByNameAsync(UserName))!;
        return user.TwoFactorEnabled;
    }

    private static string ExtractToken(string html)
    {
        Match match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"|value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"");
        Assert.True(match.Success, "Anti-forgery token was not found.");
        return match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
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
