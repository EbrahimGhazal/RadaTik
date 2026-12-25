using System.Net.Sockets;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using tik4net;

namespace RadaTik.Services.MikroTik;

/// <summary>إدارة اتصالات MikroTik مع مهلات قصيرة وإعادة محاولة محدودة (لتفادي 504).</summary>
public sealed class MikroTikConnectionSupport(ILogger<MikroTikConnectionSupport> logger)
{
    /// <summary>مهلة إرسال أوامر API بالمللي ثانية.</summary>
    public const int DefaultSendTimeoutMs = 8_000;

    /// <summary>مهلة استقبال ردود API بالمللي ثانية.</summary>
    public const int DefaultReceiveTimeoutMs = 8_000;

    /// <summary>
    /// مهلة TCP لمسار قراءة /ppp/active.
    /// DDNS/NAT يحتاج مهلة أطول؛ قصيرة جداً تُظهر «غير متصل» رغم وجود جلسات في WinBox.
    /// </summary>
    public const int QuickConnectTimeoutMs = 12_000;

    /// <summary>مهلة إرسال لمسار قراءة الجلسات الحية.</summary>
    public const int QuickSendTimeoutMs = 12_000;

    /// <summary>مهلة استقبال لمسار قراءة الجلسات الحية.</summary>
    public const int QuickReceiveTimeoutMs = 12_000;

    /// <summary>سقف انتظار قراءة راوتر واحد بما فيها فتح الاتصال (خلفية فقط).</summary>
    public const int QuickReadDeadlineMs = 25_000;

    /// <summary>
    /// سقف عملية إضافة/تحديث مشترك تفاعلي عبر API (قبل مهلة Cloudflare/~100s).
    /// يمنع تعليق خيط الطلب إلى ما لا نهاية عند بطء الراوتر.
    /// </summary>
    public const int InteractiveProvisionDeadlineMs = 35_000;

    /// <summary>عدد محاولات فتح الاتصال للعمليات التفاعلية (إضافة/مزامنة).</summary>
    public const int DefaultConnectRetries = 2;

    /// <summary>مهلة TCP لتعديل المشترك على الراوتر. أطول من قراءة الخلفية لأن مهلة 12 ثانية كانت تُسقط الحفظ.</summary>
    public const int InteractiveConnectTimeoutMs = 18_000;

    /// <summary>محاولات فتح الاتصال عند حفظ تعديل المشترك على MikroTik.</summary>
    public const int InteractiveConnectRetries = 3;

    private readonly ILogger<MikroTikConnectionSupport> _logger = logger;

    public ITikConnection CreateQuickReadConnection(MikroTikServer server)
    {
        // بدون فحص TCP منفصل: كان يفشل على DDNS رغم أن CreateConnectionWithRetry ينجح.
        // محاولتان: انقطاع NAT شائع على مسار /ppp/active.
        return CreateConnectionWithRetry(
            server,
            maxRetries: 2,
            verifyWithResourcePrint: false,
            sendTimeoutMs: QuickSendTimeoutMs,
            receiveTimeoutMs: QuickReceiveTimeoutMs);
    }

    /// <summary>
    /// اتصال مراقبة الترافك: مهلات قابلة للضبط، بدون /system/resource/print، ومحاولات قليلة.
    /// </summary>
    public ITikConnection CreateTrafficMonitoringConnection(
        MikroTikServer server,
        int sendTimeoutMs = DefaultSendTimeoutMs,
        int receiveTimeoutMs = DefaultReceiveTimeoutMs,
        int maxRetries = 1)
    {
        sendTimeoutMs = Math.Clamp(sendTimeoutMs, 1_000, 60_000);
        receiveTimeoutMs = Math.Clamp(receiveTimeoutMs, 1_000, 60_000);
        maxRetries = Math.Clamp(maxRetries, 1, 3);
        return CreateConnectionWithRetry(
            server,
            maxRetries: maxRetries,
            verifyWithResourcePrint: false,
            sendTimeoutMs: sendTimeoutMs,
            receiveTimeoutMs: receiveTimeoutMs);
    }

    public static TikConnectionType ResolveConnectionType(MikroTikServer server)
    {
        if (server.UseApiSsl || server.Port == 8729)
        {
            return TikConnectionType.ApiSsl;
        }

        return TikConnectionType.Api;
    }

    /// <summary>
    /// API-SSL على المنفذ الافتراضي 8729. تفعيل الخيار مع بقاء 8728 يحوّل المنفذ حتى لا تُفتح TLS على منفذ API النصّي.
    /// </summary>
    public static int ResolveApiPort(MikroTikServer server)
    {
        if (ResolveConnectionType(server) == TikConnectionType.ApiSsl && server.Port == 8728)
        {
            return 8729;
        }

        return server.Port;
    }

    public static bool TryReachTcp(string host, int port, int timeoutMs)
    {
        if (string.IsNullOrWhiteSpace(host) || port <= 0 || timeoutMs <= 0)
        {
            return false;
        }

        try
        {
            using TcpClient client = new();
            using CancellationTokenSource cts = new(timeoutMs);
            client.ConnectAsync(host, port, cts.Token).AsTask().GetAwaiter().GetResult();
            return client.Connected;
        }
        catch
        {
            return false;
        }
    }

    public ITikConnection CreateConnectionWithRetry(
        MikroTikServer server,
        int maxRetries = DefaultConnectRetries,
        bool verifyWithResourcePrint = true,
        int sendTimeoutMs = DefaultSendTimeoutMs,
        int receiveTimeoutMs = DefaultReceiveTimeoutMs,
        int? tcpTimeoutMs = null)
    {
        if (maxRetries < 1)
        {
            maxRetries = 1;
        }

        ITikConnection? connection = null;
        Exception? lastException = null;

        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                _logger.LogInformation(
                    "محاولة الاتصال بالخادم {Host}:{Port} ({Attempt}/{Max})",
                    server.Host,
                    ResolveApiPort(server),
                    attempt,
                    maxRetries);

                connection = OpenConnectionWithTimeouts(server, sendTimeoutMs, receiveTimeoutMs, tcpTimeoutMs);

                if (verifyWithResourcePrint)
                {
                    try
                    {
                        ITikCommand testCmd = connection.CreateCommand("/system/resource/print");
                        testCmd.ExecuteList();
                    }
                    catch (Exception testEx) when (
                        MikroTikApiSupport.IsEmptyResponse(testEx)
                        || testEx.Message.Contains("permission", StringComparison.OrdinalIgnoreCase)
                        || testEx.Message.Contains("not enough", StringComparison.OrdinalIgnoreCase))
                    {
                        _logger.LogDebug(
                            testEx,
                            "تم تسجيل الدخول إلى {Host} لكن أمر الفحص غير متاح — يُتابع الاتصال",
                            server.Host);
                    }
                }

                return connection;
            }
            catch (Exception ex)
            {
                lastException = ex;
                _logger.LogWarning(ex, "فشلت محاولة الاتصال {Attempt}/{Max}", attempt, maxRetries);

                TryDispose(connection);
                connection = null;

                // لا فائدة من إعادة المحاولة عند خطأ اسم المستخدم/كلمة المرور.
                if (MikroTikErrorFormatter.IsAuthFailure(ex))
                {
                    break;
                }

                // عند انتهاء مهلة TCP/رفض الاتصال: محاولة إضافية واحدة سريعة فقط دون انتظار طويل.
                if (attempt < maxRetries)
                {
                    int delayMs = IsHardConnectFailure(ex) ? 300 : (int)Math.Pow(2, attempt) * 400;
                    Thread.Sleep(delayMs);
                }
            }
        }

        throw new InvalidOperationException(
            $"فشل الاتصال بالخادم {server.Host}:{ResolveApiPort(server)} بعد {maxRetries} محاولات (تحقق من API/الجدار الناري).",
            lastException);
    }

    public async Task<T> ExecuteWithRetry<T>(
        MikroTikServer server,
        Func<ITikConnection, T> operation,
        int maxRetries = 2)
    {
        Exception? lastException = null;

        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            ITikConnection? connection = null;
            try
            {
                // لا نضاعف المحاولات: فتح اتصال واحد لكل محاولة عملية.
                connection = CreateConnectionWithRetry(server, maxRetries: 1, verifyWithResourcePrint: true);
                T result = operation(connection);
                connection.Dispose();
                return result;
            }
            catch (Exception ex)
            {
                lastException = ex;
                _logger.LogWarning(ex, "فشلت عملية MikroTik في المحاولة {Attempt}/{Max}", attempt, maxRetries);

                TryDispose(connection);

                if (MikroTikErrorFormatter.IsAuthFailure(ex))
                {
                    break;
                }

                if (attempt < maxRetries && IsTransient(ex))
                {
                    int delayMs = IsHardConnectFailure(ex) ? 300 : (int)Math.Pow(2, attempt) * 500;
                    await Task.Delay(delayMs);
                    continue;
                }

                throw;
            }
        }

        throw new InvalidOperationException($"فشلت العملية بعد {maxRetries} محاولات", lastException);
    }

    private static ITikConnection OpenConnectionWithTimeouts(
        MikroTikServer server,
        int sendTimeoutMs = DefaultSendTimeoutMs,
        int receiveTimeoutMs = DefaultReceiveTimeoutMs,
        int? tcpTimeoutMs = null)
    {
        // دائماً نص صريح: لا ترسل enc:: إلى MikroTik حتى لو تجاوز التحويل في EF.
        string user = SensitiveDataProtector.ToPlaintext(server.User) ?? server.User;
        string? pass = SensitiveDataProtector.ToPlaintext(server.Pass);
        if (string.IsNullOrEmpty(pass))
        {
            throw new InvalidOperationException(
                $"كلمة مرور API فارغة أو غير قابلة للفك للخادم {server.Host}:{server.Port}.");
        }

        // مهلة TCP صريحة قبل Open: Send/Receive وحدهما لا تحدّان انتظار connect على راوتر غير متاح.
        int port = ResolveApiPort(server);
        int connectTimeoutMs = tcpTimeoutMs is > 0 ? tcpTimeoutMs.Value : QuickConnectTimeoutMs;
        if (!TryReachTcp(server.Host, port, connectTimeoutMs))
        {
            throw new TimeoutException(
                $"تعذر فتح منفذ TCP إلى {server.Host}:{port} خلال {connectTimeoutMs}ms.");
        }

        ITikConnection connection = ConnectionFactory.CreateConnection(ResolveConnectionType(server));
        connection.SendTimeout = sendTimeoutMs;
        connection.ReceiveTimeout = receiveTimeoutMs;
        connection.Open(server.Host, port, user, pass);
        return connection;
    }

    private static void TryDispose(ITikConnection? connection)
    {
        if (connection is null)
        {
            return;
        }

        try
        {
            connection.Dispose();
        }
        catch
        {
            // ignore dispose errors on failed sockets
        }
    }

    public static bool IsHardConnectFailure(Exception ex)
    {
        for (Exception? current = ex; current != null; current = current.InnerException)
        {
            if (current is SocketException or TimeoutException or IOException)
            {
                return true;
            }

            string message = current.Message ?? string.Empty;
            if (message.Contains("timed out", StringComparison.OrdinalIgnoreCase)
                || message.Contains("timeout", StringComparison.OrdinalIgnoreCase)
                || message.Contains("actively refused", StringComparison.OrdinalIgnoreCase)
                || message.Contains("connection refused", StringComparison.OrdinalIgnoreCase)
                || message.Contains("No connection could be made", StringComparison.OrdinalIgnoreCase)
                || message.Contains("فشل الاتصال بالخادم", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTransient(Exception ex) =>
        IsHardConnectFailure(ex) ||
        ex.Message.Contains("connection", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("transport", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("forcibly closed", StringComparison.OrdinalIgnoreCase);
}
