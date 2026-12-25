using System.Data;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using IPNetwork = Microsoft.AspNetCore.HttpOverrides.IPNetwork;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Razor.RuntimeCompilation;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Filters;
using RadaTik.Middleware;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.SystemAdminPricing;
using RadaTik.Services.PricingPolicies;
using RadaTik.Services.MikroTikSync;
using RadaTik.Services.SectorRadio;
using RadaTik.Services.Traffic;
using RadaTik.Hubs;
using RadaTik.Navigation;
using RadaTik.Routing;

namespace RadaTik
{
    public class Program
    {
        public static void Main(string[] args)
        {
            if (ProgramCommandTasks.IsPrintBootstrapIdentityCommand(args))
            {
                ProgramCommandTasks.PrintBootstrapIdentityValues();
                return;
            }

            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

            // Plain HTTP inside Docker: skip HTTPS redirects. Production cookies stay Secure when users hit HTTPS at the edge.
            bool insecureHttp = builder.Configuration.GetValue<bool>("RadaTik:InsecureHttp")
                || string.Equals(
                    Environment.GetEnvironmentVariable("RADATIK_INSECURE_HTTP"),
                    "true",
                    StringComparison.OrdinalIgnoreCase);
            bool isTestMode = builder.Environment.IsEnvironment("Testing")
                || string.Equals(Environment.GetEnvironmentVariable("RADATIK_TEST_MODE"), "true", StringComparison.OrdinalIgnoreCase);
            bool disableHostedServices = isTestMode
                || builder.Configuration.GetValue<bool>("RadaTik:DisableHostedServices")
                || string.Equals(Environment.GetEnvironmentVariable("RADATIK_DISABLE_HOSTED_SERVICES"), "true", StringComparison.OrdinalIgnoreCase);
            bool skipStartupDataInit = isTestMode
                || builder.Configuration.GetValue<bool>("RadaTik:SkipStartupDataInit")
                || string.Equals(Environment.GetEnvironmentVariable("RADATIK_SKIP_STARTUP_DATA_INIT"), "true", StringComparison.OrdinalIgnoreCase);
            // Behind TLS terminator: SameAsRequest + ForwardedHeaders → Secure cookies when X-Forwarded-Proto=https.
            CookieSecurePolicy cookieSecure = insecureHttp
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;

            builder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                // Trust forwarded headers only from loopback and private Docker/LAN hops.
                options.KnownProxies.Clear();
                options.KnownNetworks.Clear();
                options.KnownNetworks.Add(new IPNetwork(System.Net.IPAddress.Loopback, 8));
                options.KnownNetworks.Add(new IPNetwork(System.Net.IPAddress.IPv6Loopback, 128));
                options.KnownNetworks.Add(new IPNetwork(System.Net.IPAddress.Parse("10.0.0.0"), 8));
                options.KnownNetworks.Add(new IPNetwork(System.Net.IPAddress.Parse("172.16.0.0"), 12));
                options.KnownNetworks.Add(new IPNetwork(System.Net.IPAddress.Parse("192.168.0.0"), 16));
                options.ForwardLimit = 2;
                // Cloudflare may send CF-Connecting-IP; keep X-Forwarded-* as source of truth for HTTPS cookies.
                options.RequireHeaderSymmetry = false;
            });

        // Data protection configuration
        DirectoryInfo dataProtectionKeys = RadaTikDataProtection.EnsureKeysDirectory();
        builder.Services.AddDataProtection()
            .PersistKeysToFileSystem(dataProtectionKeys)
            .SetApplicationName("RadaTik");


            // Add services to the container.
            builder.Services.AddScoped<AuditActionFilter>();
            IMvcBuilder mvcBuilder = builder.Services.AddControllersWithViews(options =>
            {
                // تدقيق تلقائي لكل العمليات غير GET
                options.Filters.Add<AuditActionFilter>();
                // فرض CSRF على كل طلبات تغيير الحالة ما لم يُستثنَ صراحةً
                options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
                options.Filters.Add(new TypeFilterAttribute(typeof(EmployeeGrantedPageFilter)));
                options.Filters.Add(new TypeFilterAttribute(typeof(RootClientsGetRedirectFilter)));
                options.Conventions.Add(new EmployeeCompanyAdminAccessConvention());
                options.Conventions.Add(new SystemEmployeeAdminAccessConvention());
            });

            ServiceDescriptor? linkGeneratorDescriptor = builder.Services.LastOrDefault(d => d.ServiceType == typeof(LinkGenerator));
            if (linkGeneratorDescriptor != null)
            {
                builder.Services.Remove(linkGeneratorDescriptor);
                builder.Services.Add(ServiceDescriptor.Describe(
                    typeof(LinkGenerator),
                    sp =>
                    {
                        LinkGenerator inner = linkGeneratorDescriptor.ImplementationInstance as LinkGenerator
                            ?? (LinkGenerator?)linkGeneratorDescriptor.ImplementationFactory?.Invoke(sp)
                            ?? (linkGeneratorDescriptor.ImplementationType != null
                                ? (LinkGenerator)ActivatorUtilities.CreateInstance(sp, linkGeneratorDescriptor.ImplementationType)
                                : null)
                            ?? throw new InvalidOperationException("LinkGenerator registration is missing.");
                        return new TenantAreaLinkGenerator(inner);
                    },
                    linkGeneratorDescriptor.Lifetime));
            }

            // في التطوير: تحميل الـ .cshtml من القرص حتى لا تعتمد على مجموعات العرض المجمّعة فقط (يُصلح "view not found" عند تعارض البناء).
            if (builder.Environment.IsDevelopment())
            {
                mvcBuilder.AddRazorRuntimeCompilation();
            }

            // Razor Views / Areas configuration
            // لا نضيف مسارات المناطق إلى ViewLocationFormats العامة، حتى لا يختار المحرك عرضاً
            // من منطقة (مثل SystemAdmin/Views/Account/Profile) عند استدعاء Controller من الجذر
            // (مثل Account/Profile) فيحدث تعارض نوع النموذج (ProfileViewModel vs SystemAdminProfileViewModel).
            // عرض كل منطقة يُختار تلقائياً عبر AreaViewLocationFormats عندما يكون الطلب ضمن تلك المنطقة.
            builder.Services.Configure<RazorViewEngineOptions>(options =>
            {
                // عروض العملاء والطلبات والمستقبلات والقطاعات للموظف تُؤخذ من قوالب المدير إن لم توجد نسخة موظف.
                options.ViewLocationExpanders.Add(new CompanyEmployeeMikroTikViewLocationExpander());
            });

            // إضافة Session
            builder.Services.AddSession(options =>
            {
                options.IdleTimeout = TimeSpan.FromMinutes(30);
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = cookieSecure;
            });

            builder.Services.AddMemoryCache();

            // Configure DbContext with SQL Server + durable MikroTik sync outbox
            builder.Services.AddSingleton<IMikroTikSyncQueue, MikroTikSyncQueue>();
            builder.Services.AddScoped<MikroTikSaveChangesInterceptor>();
            builder.Services.AddSingleton<RadaTik.Services.Notifications.INativePushQueue, RadaTik.Services.Notifications.NativePushQueue>();
            builder.Services.AddScoped<RadaTik.Services.Notifications.NativePushSaveChangesInterceptor>();
            builder.Services.AddHttpClient("Fcm", client =>
            {
                client.Timeout = TimeSpan.FromSeconds(20);
            });
            builder.Services.AddSingleton<RadaTik.Services.Notifications.IFcmPushSender, RadaTik.Services.Notifications.FcmPushSender>();
            builder.Services.AddScoped<RadaTik.Services.Notifications.NativePushDispatcher>();
            builder.Services.AddDbContext<ApplicationDbContext>((sp, options) =>
            {
                options.UseSqlServer(builder.Configuration.GetConnectionString("MyDBConnection"));
                options.ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
                options.AddInterceptors(
                    sp.GetRequiredService<MikroTikSaveChangesInterceptor>(),
                    sp.GetRequiredService<RadaTik.Services.Notifications.NativePushSaveChangesInterceptor>());
            });

            // Configure Identity
            builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                // حد Identity منخفض حتى تُزامَن كلمات مرور المشترك وMikroTik القصيرة.
                // مدير النظام ومدير الشركة والموظف ونقطة التحصيل يُراجعون في StrongPasswordValidator.
                ClientPasswordRules.ConfigureIdentityOptions(options.Password);

                // User settings
                options.User.RequireUniqueEmail = true;

                // SignIn settings
                options.SignIn.RequireConfirmedEmail = false;
                options.SignIn.RequireConfirmedAccount = false;

                // Lockout settings (mitigate brute-force attempts) — tighter for privileged accounts
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 3;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(30);
            })
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders()
            .AddSignInManager<RadaTikSignInManager>();

            builder.Services.AddScoped<TwoFactorDeviceRememberCookie>();
            builder.Services.AddScoped<IPasswordValidator<ApplicationUser>, StrongPasswordValidator>();
            builder.Services.AddScoped<IPasswordValidator<ApplicationUser>, ClientPasswordValidator>();

            // Cookie settings
            builder.Services.ConfigureApplicationCookie(options =>
            {
                // Friendly URLs (new structure)
                // المطلوب: إظهار Account بدل regLog في عنوان الصفحة
                options.LoginPath = "/Account/login";
                options.LogoutPath = "/Account/logout";
                options.AccessDeniedPath = "/Account/accessDenied";
                options.ExpireTimeSpan = TimeSpan.FromHours(4);
                options.SlidingExpiration = true;
                options.Cookie.Name = ".RadaTik.Auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = cookieSecure;
                options.Events = new CookieAuthenticationEvents
                {
                    OnSigningIn = context =>
                    {
                        if (NativeAppContext.Detect(context.HttpContext.Request) != null)
                        {
                            context.Properties.IsPersistent = true;
                            // Native apps: 14 days max (was 30/90) to limit stolen-session impact.
                            context.Properties.ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14);
                        }

                        return Task.CompletedTask;
                    }
                };
            });

            // "تذكر هذا الجهاز" يعتمد على كوكي Identity منفصل — يجب أن يطابق سياسة Secure خلف Cloudflare/HTTP.
            int rememberDeviceDays = TwoFactorPolicy.ResolveRememberDeviceDays(builder.Configuration);
            builder.Services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorRememberMeScheme, options =>
            {
                options.Cookie.Name = ".RadaTik.2FARemember";
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = cookieSecure;
                options.Cookie.Path = "/";
                options.ExpireTimeSpan = TimeSpan.FromDays(rememberDeviceDays);
                options.SlidingExpiration = true;
            });
            builder.Services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, options =>
            {
                options.Cookie.Name = ".RadaTik.2FAUserId";
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = cookieSecure;
                options.Cookie.Path = "/";
            });

            builder.Services.Configure<FormOptions>(options =>
            {
                options.MultipartBodyLengthLimit = 20 * 1024 * 1024; // 20 MB
                options.ValueCountLimit = 2048;
            });
            builder.Services.Configure<Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions>(options =>
            {
                options.Limits.MaxRequestBodySize = 20 * 1024 * 1024;
                options.Limits.MaxRequestHeadersTotalSize = 64 * 1024;
            });

            builder.Services.AddAbuseProtection();

            builder.Services.AddAntiforgery(options =>
            {
                options.HeaderName = "X-CSRF-TOKEN";
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = cookieSecure;
            });

            builder.Services.RegisterApplicationServices();

            // خدمة التسعيرات (تُطبَّق على واجهات مدراء الشركات)
            builder.Services.RegisterPricingServices();

            builder.Services.RegisterSectorRadioServices();

            // Ensure authorization services are registered (policies/handlers)
            builder.Services.AddAuthorization(options =>
            {
                // أي مسار بلا AllowAnonymous أو Authorize يتطلب جلسة.
                options.FallbackPolicy = new AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser()
                    .Build();
            });
            builder.Services.AddHealthChecks()
                .AddDbContextCheck<ApplicationDbContext>("sql");

            builder.Services.RegisterHostedServices(includeHostedServices: !disableHostedServices);

            // MikroTik interface traffic (SignalR: NetworkAdministrator + Client portal)
            builder.Services.RegisterTrafficMonitoringServices(
                builder.Environment,
                includeHostedServices: !disableHostedServices);

            // إضافة خدمة التسجيل
            builder.Services.AddLogging();


            WebApplication app = builder.Build();

            {
                ILogger startupClockLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("RadaTik.AppClock");
                DateTime damascusNow = Helpers.AppClock.Now;
                DateTime utcNow = DateTime.UtcNow;
                DateTime serverLocalNow = DateTime.Now;
                startupClockLogger.LogInformation(
                    "App clock locked to {TimeZoneId}. Damascus={Damascus:o} Utc={Utc:o} ServerLocal={ServerLocal:o} ProcessTZ={ProcessTZ}",
                    Helpers.AppClock.TimeZoneId,
                    damascusNow,
                    utcNow,
                    serverLocalNow,
                    Environment.GetEnvironmentVariable("TZ") ?? "(unset)");
            }

            // Configure the HTTP request pipeline.
            app.UseForwardedHeaders();
            app.UseMiddleware<AttackSurfaceHardeningMiddleware>();

            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // Emit HSTS even when TLS terminates in front of the container.
                app.UseHsts();
            }

            app.UseMiddleware<SecurityHeadersMiddleware>();
            if (!insecureHttp)
            {
                app.UseHttpsRedirection();
            }

            var staticContentTypes = new FileExtensionContentTypeProvider();
            staticContentTypes.Mappings[".apk"] = "application/vnd.android.package-archive";
            string webRootPath = app.Environment.WebRootPath
                ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");
            // React /app retired: the live UI is Razor. Block the old SPA and its static files.
            app.Use(async (context, next) =>
            {
                if (IsRetiredSpaPath(context.Request.Path))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                await next(context);
            });

            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new UploadsBlockingFileProvider(
                    new Microsoft.Extensions.FileProviders.PhysicalFileProvider(webRootPath)),
                ContentTypeProvider = staticContentTypes
            });

            app.UseRouting();
            app.UseRateLimiter();
            app.UseSession(); // إضافة Session middleware
            app.UseAuthentication();
            app.UseMiddleware<TrustedDeviceCookieMiddleware>();
            app.UseMiddleware<NativeAppRoleMiddleware>();
            app.UseMiddleware<PublicVisitorCounterMiddleware>();
            app.UseMiddleware<NetworkTenantMiddleware>();
            app.UseMiddleware<ProtectedUploadsMiddleware>();
            app.UseMiddleware<LegacyRootControllerRedirectMiddleware>();
            app.UseMiddleware<AreaIsolationMiddleware>();
            app.UseAuthorization();
            app.UseMiddleware<TwoFactorSetupMiddleware>();
            app.UseMiddleware<SystemAdminSetupMiddleware>();
            app.UseMiddleware<NetworkManagerSetupMiddleware>();
            app.UseMiddleware<ClientPortalSetupMiddleware>();
            app.UseMiddleware<MustChangePasswordMiddleware>();
            app.UseMiddleware<CompanyFreezeGuardMiddleware>();

            app.MapRadaTikRoutes();

            // تطبيق الهجرات المعلقة (مثل عمود Address) قبل أي استخدام لقاعدة البيانات
            if (!skipStartupDataInit)
            {
                using IServiceScope scope = app.Services.CreateScope();
                ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                try
                {
                    db.Database.Migrate();
                    ILogger<Program> migrateLogger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
                    SchemaColumnRepair.EnsurePendingColumnsAsync(db, migrateLogger).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    ILogger<Program> logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
                    logger.LogCritical(ex, "فشل تطبيق الهجرات. سيتم إيقاف التطبيق لتجنب تشغيله على schema غير متوافقة.");
                    throw;
                }
            }

            // إنشاء الأدوار، حساب مدير النظام الافتراضي (admin)، والبذور الأساسية.
            if (!skipStartupDataInit)
            {
                ProgramSeedingTasks.CreateDefaultRolesAndSeedData(app.Services).GetAwaiter().GetResult();
            }

            if (ProgramCommandTasks.IsEnsureDefaultAdminSqlCommand(args))
            {
                bool reset = args.Any(a => string.Equals(a, "--reset-password", StringComparison.OrdinalIgnoreCase));
                ProgramCommandTasks.EnsureDefaultAdminViaSqlAsync(app.Services, reset).GetAwaiter().GetResult();
                return;
            }

            if (ProgramCommandTasks.IsBootstrapAdminCommand(args))
            {
                ProgramCommandTasks.BootstrapSystemAdministratorAsync(app.Services, args).GetAwaiter().GetResult();
                return;
            }

            if (ProgramCommandTasks.IsReencryptSensitiveFieldsCommand(args))
            {
                ProgramCommandTasks.ReencryptSensitiveFieldsAsync(app.Services).GetAwaiter().GetResult();
                return;
            }

            app.MapHealthChecks("/health", new HealthCheckOptions
            {
                ResponseWriter = async (context, report) =>
                {
                    context.Response.ContentType = "text/plain; charset=utf-8";
                    await context.Response.WriteAsync(
                        report.Status == HealthStatus.Healthy ? "Healthy" : "Unhealthy");
                }
            }).AllowAnonymous();
            app.Run();
        }

        /// <summary>
        /// المسار القديم /app كان واجهة React. أُلغي، ولا يُطابق /apple أو غيره.
        /// </summary>
        private static bool IsRetiredSpaPath(PathString requestPath)
        {
            string path = requestPath.Value ?? string.Empty;
            if (path.Length < 4 || !path.StartsWith("/app", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return path.Length == 4 || path[4] == '/' || path[4] == '?';
        }

    }
}
