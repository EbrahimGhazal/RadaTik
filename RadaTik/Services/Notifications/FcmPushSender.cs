using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;

namespace RadaTik.Services.Notifications;

public interface IFcmPushSender
{
    bool IsConfigured { get; }
    Task<FcmSendResult> SendAsync(string deviceToken, string title, string body, string openUrl, int notificationId, CancellationToken cancellationToken);
}

public readonly record struct FcmSendResult(bool Delivered, bool TokenInvalid);

public sealed class FcmPushSender : IFcmPushSender
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<FcmPushSender> _logger;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _accessTokenExpiresAt;
    private FcmCredentials? _credentials;
    private bool _credentialsLoaded;

    public FcmPushSender(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<FcmPushSender> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    public bool IsConfigured => LoadCredentials() != null;

    public async Task<FcmSendResult> SendAsync(
        string deviceToken,
        string title,
        string body,
        string openUrl,
        int notificationId,
        CancellationToken cancellationToken)
    {
        FcmCredentials? credentials = LoadCredentials();
        if (credentials == null)
        {
            return new FcmSendResult(false, false);
        }

        string accessToken = await GetAccessTokenAsync(credentials, cancellationToken);
        var payload = new
        {
            message = new
            {
                token = deviceToken,
                notification = new { title, body },
                data = new Dictionary<string, string>
                {
                    ["openUrl"] = openUrl,
                    ["notificationId"] = notificationId.ToString()
                },
                android = new
                {
                    priority = "HIGH",
                    notification = new
                    {
                        channel_id = "radatik_alerts",
                        icon = "ic_notification",
                        sound = "default",
                        default_vibrate_timings = true,
                        notification_priority = "PRIORITY_HIGH"
                    }
                }
            }
        };

        HttpClient client = _httpClientFactory.CreateClient("Fcm");
        using HttpRequestMessage request = new(
            HttpMethod.Post,
            $"https://fcm.googleapis.com/v1/projects/{credentials.ProjectId}/messages:send");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        string responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            return new FcmSendResult(true, false);
        }

        bool invalid = responseBody.Contains("UNREGISTERED", StringComparison.OrdinalIgnoreCase)
            || responseBody.Contains("NOT_FOUND", StringComparison.OrdinalIgnoreCase)
            || responseBody.Contains("INVALID_ARGUMENT", StringComparison.OrdinalIgnoreCase);
        _logger.LogWarning("FCM send failed ({Status}): {Body}", (int)response.StatusCode, responseBody);
        return new FcmSendResult(false, invalid);
    }

    private async Task<string> GetAccessTokenAsync(FcmCredentials credentials, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_accessToken) && DateTimeOffset.UtcNow < _accessTokenExpiresAt)
        {
            return _accessToken;
        }

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrWhiteSpace(_accessToken) && DateTimeOffset.UtcNow < _accessTokenExpiresAt)
            {
                return _accessToken;
            }

            string assertion = FcmJwt.CreateAssertion(credentials.ClientEmail, credentials.PrivateKey, DateTimeOffset.UtcNow);
            HttpClient client = _httpClientFactory.CreateClient("Fcm");
            using FormUrlEncodedContent content = new(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = assertion
            });
            using HttpResponseMessage response = await client.PostAsync("https://oauth2.googleapis.com/token", content, cancellationToken);
            string json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException("تعذر الحصول على رمز وصول FCM.");
            }

            using JsonDocument doc = JsonDocument.Parse(json);
            _accessToken = doc.RootElement.GetProperty("access_token").GetString();
            int expiresIn = doc.RootElement.TryGetProperty("expires_in", out JsonElement expires)
                ? expires.GetInt32()
                : 3600;
            _accessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn - 120));
            return _accessToken ?? throw new InvalidOperationException("رمز وصول FCM فارغ.");
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private FcmCredentials? LoadCredentials()
    {
        if (_credentialsLoaded)
        {
            return _credentials;
        }

        _credentialsLoaded = true;
        try
        {
            string? json = _configuration["Fcm:ServiceAccountJson"];
            if (string.IsNullOrWhiteSpace(json))
            {
                string? path = ResolveCredentialPath();
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    json = File.ReadAllText(path);
                }
            }

            if (string.IsNullOrWhiteSpace(json))
            {
                _logger.LogWarning("FCM غير مهيأ: أضف ملف حساب الخدمة لإرسال إشعارات الخلفية.");
                return null;
            }

            using JsonDocument doc = JsonDocument.Parse(json);
            string projectId = _configuration["Fcm:ProjectId"]
                ?? doc.RootElement.GetProperty("project_id").GetString()
                ?? string.Empty;
            string clientEmail = doc.RootElement.GetProperty("client_email").GetString() ?? string.Empty;
            string privateKey = doc.RootElement.GetProperty("private_key").GetString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(projectId) || string.IsNullOrWhiteSpace(clientEmail) || string.IsNullOrWhiteSpace(privateKey))
            {
                _logger.LogWarning("ملف حساب خدمة FCM ناقص.");
                return null;
            }

            _credentials = new FcmCredentials(projectId, clientEmail, privateKey);
            return _credentials;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "تعذر قراءة إعدادات FCM.");
            return null;
        }
    }

    private string? ResolveCredentialPath()
    {
        string? configured = _configuration["Fcm:ServiceAccountJsonPath"];
        string[] candidates =
        [
            configured ?? string.Empty,
            "/run/secrets/fcm-service-account.json",
            "/opt/radatik/secrets/fcm-service-account.json",
            Path.Combine(_environment.ContentRootPath, "secrets", "fcm-service-account.json"),
            Path.Combine(_environment.ContentRootPath, "fcm-service-account.json")
        ];
        return candidates.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path));
    }

    private sealed record FcmCredentials(string ProjectId, string ClientEmail, string PrivateKey);
}

public sealed class NativePushDispatcher
{
    private readonly ApplicationDbContext _db;
    private readonly IFcmPushSender _sender;
    private readonly Microsoft.AspNetCore.Identity.UserManager<RadaTik.Models.ApplicationUser> _userManager;
    private readonly ILogger<NativePushDispatcher> _logger;

    public NativePushDispatcher(
        ApplicationDbContext db,
        IFcmPushSender sender,
        Microsoft.AspNetCore.Identity.UserManager<RadaTik.Models.ApplicationUser> userManager,
        ILogger<NativePushDispatcher> logger)
    {
        _db = db;
        _sender = sender;
        _userManager = userManager;
        _logger = logger;
    }

    public async Task SendAsync(int notificationId, CancellationToken cancellationToken)
    {
        if (!_sender.IsConfigured)
        {
            return;
        }

        var notification = await _db.UserNotifications
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == notificationId, cancellationToken);
        if (notification == null)
        {
            return;
        }

        List<RadaTik.Models.NativePushDevice> devices = await _db.NativePushDevices
            .Where(d => d.UserId == notification.UserId)
            .ToListAsync(cancellationToken);
        if (devices.Count == 0)
        {
            return;
        }

        RadaTik.Models.ApplicationUser? user = await _userManager.FindByIdAsync(notification.UserId);
        IList<string> roles = user == null ? [] : await _userManager.GetRolesAsync(user);
        string openUrl = NativePushOpenUrl.ForRoles(roles);

        foreach (RadaTik.Models.NativePushDevice device in devices)
        {
            try
            {
                FcmSendResult result = await _sender.SendAsync(
                    device.Token,
                    notification.Title,
                    notification.Message,
                    openUrl,
                    notification.Id,
                    cancellationToken);
                if (result.TokenInvalid)
                {
                    _db.NativePushDevices.Remove(device);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "فشل إرسال إشعار FCM للجهاز {DeviceId}.", device.Id);
            }
        }

        if (_db.ChangeTracker.HasChanges())
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }
}
