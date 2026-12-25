using System.Globalization;
using RadaTik.Models;
using RadaTik.Services.MikroTik;
using tik4net;

namespace RadaTik.Services.Traffic;

public sealed class ClientOnlineDownloadCounter
{
    public string UserName { get; init; } = "";
    public long DownloadBytes { get; init; }
}

public sealed class ClientPppSessionReadiness
{
    public bool SessionOnline { get; init; }
    public bool InterfaceFound { get; init; }
    public bool InterfaceRunning { get; init; }
    public string? InterfaceName { get; init; }
    public string? Address { get; init; }
    public string? MacAddress { get; init; }
    public string? Uptime { get; init; }

    /// <summary>بايتات التحميل للمشترك (من الراوتر إلى العميل).</summary>
    public long RxBytes { get; init; }

    /// <summary>بايتات الرفع للمشترك (من العميل إلى الراوتر).</summary>
    public long TxBytes { get; init; }

    public long RxPackets { get; init; }
    public long TxPackets { get; init; }

    public bool IsReady => SessionOnline && InterfaceFound && InterfaceRunning;

    public string? BlockReasonAr { get; init; }
}

/// <summary>
/// يتحقق من اتصال حساب المشترك على MikroTik وأن واجهة PPPoE المرتبطة تعمل.
/// </summary>
public sealed class ClientPppSessionReadinessService(MikroTikConnectionSupport connectionSupport)
{
    private readonly MikroTikConnectionSupport _connectionSupport = connectionSupport;

    /// <summary>
    /// يقرأ عدّادات التحميل لكل جلسة PPP نشطة على السيرفر (اتصال واحد).
    /// </summary>
    public IReadOnlyList<ClientOnlineDownloadCounter> ReadOnlineDownloadCounters(MikroTikServer server)
    {
        if (server == null)
        {
            return [];
        }

        using var connection = _connectionSupport.CreateTrafficMonitoringConnection(
            server,
            sendTimeoutMs: 20_000,
            receiveTimeoutMs: 35_000,
            maxRetries: 2);

        IList<ITikReSentence> sessions = ReadActivePppRows(connection);
        IList<ITikReSentence> interfaces = ExecuteInterfacePrintWithStats(connection);
        Dictionary<string, (long DownloadBytes, long UploadBytes)> ifaceByName =
            new(StringComparer.OrdinalIgnoreCase);
        foreach (ITikReSentence row in interfaces)
        {
            string name = GetWordCi(row, "name");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var mapped = MapInterfaceRow(row);
            ifaceByName[name] = (mapped.DownloadBytes, mapped.UploadBytes);
        }

        List<ClientOnlineDownloadCounter> result = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (ITikReSentence row in sessions)
        {
            string userName = GetWordCi(row, "name").Trim();
            if (userName.Length == 0 || !seen.Add(userName))
            {
                continue;
            }

            long downloadBytes = 0;
            long uploadBytes = 0;
            if (!ClientMonthlyDownloadPolicy.TryParseSlashPair(
                    CoalesceWordCi(row, "bytes", "byte"), out downloadBytes, out uploadBytes))
            {
                downloadBytes = ParseLong(CoalesceWordCi(row, "tx-byte", "tx-bytes", "bytes-out"));
                uploadBytes = ParseLong(CoalesceWordCi(row, "rx-byte", "rx-bytes", "bytes-in"));
            }

            if (TryResolveInterfaceCounters(ifaceByName, interfaces, userName, out long ifaceDownload, out long _)
                && ifaceDownload > 0)
            {
                downloadBytes = ifaceDownload;
            }

            result.Add(new ClientOnlineDownloadCounter
            {
                UserName = userName,
                DownloadBytes = downloadBytes < 0 ? 0 : downloadBytes,
            });
        }

        return result;
    }

    public ClientPppSessionReadiness Probe(MikroTikServer server, string pppUserName)
    {
        if (server == null || string.IsNullOrWhiteSpace(pppUserName))
        {
            return NotReady("تعذر التحقق من الاتصال: بيانات الحساب أو الخادم غير مكتملة.");
        }

        try
        {
            using var connection = _connectionSupport.CreateQuickReadConnection(server);

            if (!TryReadPppSession(
                    connection,
                    pppUserName.Trim(),
                    out long downloadBytes,
                    out long uploadBytes,
                    out long downloadPackets,
                    out long uploadPackets,
                    out string? address,
                    out string? mac,
                    out string? uptime))
            {
                return new ClientPppSessionReadiness
                {
                    SessionOnline = false,
                    InterfaceFound = false,
                    InterfaceRunning = false,
                    BlockReasonAr =
                        "الحساب غير متصل حالياً على الشبكة. يجب أن تكون جلسة الاشتراك فعّالة حتى لو كنت خارج المنزل.",
                };
            }

            var iface = TryFindSubscriberInterface(connection, pppUserName.Trim());
            if (iface is not null && (iface.Value.DownloadBytes > 0 || iface.Value.UploadBytes > 0
                                      || downloadBytes == 0 && uploadBytes == 0))
            {
                // واجهة PPPoE أدق لعدادات البايتات من /ppp/active في معظم إصدارات RouterOS.
                if (iface.Value.DownloadBytes > 0 || iface.Value.UploadBytes > 0)
                {
                    downloadBytes = iface.Value.DownloadBytes;
                    uploadBytes = iface.Value.UploadBytes;
                }

                if (iface.Value.DownloadPackets > 0 || iface.Value.UploadPackets > 0)
                {
                    downloadPackets = iface.Value.DownloadPackets;
                    uploadPackets = iface.Value.UploadPackets;
                }
            }

            if (iface is null)
            {
                return new ClientPppSessionReadiness
                {
                    SessionOnline = true,
                    InterfaceFound = false,
                    InterfaceRunning = false,
                    Address = address,
                    MacAddress = mac,
                    Uptime = uptime,
                    RxBytes = downloadBytes,
                    TxBytes = uploadBytes,
                    RxPackets = downloadPackets,
                    TxPackets = uploadPackets,
                    BlockReasonAr =
                        "الحساب متصل لكن لم يتم العثور على واجهة PPPoE المرتبطة به على الراوتر.",
                };
            }

            if (!iface.Value.Running)
            {
                return new ClientPppSessionReadiness
                {
                    SessionOnline = true,
                    InterfaceFound = true,
                    InterfaceRunning = false,
                    InterfaceName = iface.Value.Name,
                    Address = address,
                    MacAddress = mac,
                    Uptime = uptime,
                    RxBytes = downloadBytes,
                    TxBytes = uploadBytes,
                    RxPackets = downloadPackets,
                    TxPackets = uploadPackets,
                    BlockReasonAr =
                        $"الواجهة «{iface.Value.Name}» موجودة لكنها غير شغّالة حالياً. أعد الاتصال ثم حاول مجدداً.",
                };
            }

            return new ClientPppSessionReadiness
            {
                SessionOnline = true,
                InterfaceFound = true,
                InterfaceRunning = true,
                InterfaceName = iface.Value.Name,
                Address = address,
                MacAddress = mac,
                Uptime = uptime,
                RxBytes = downloadBytes,
                TxBytes = uploadBytes,
                RxPackets = downloadPackets,
                TxPackets = uploadPackets,
            };
        }
        catch (Exception)
        {
            return NotReady("تعذر الاتصال بخادم MikroTik للتحقق من حالة الحساب. حاول بعد لحظات.");
        }
    }

    /// <summary>
    /// يقرأ جلسة PPP النشطة. عدّاد التحميل = المرسل من الراوتر إلى العميل.
    /// </summary>
    public static bool TryReadPppSession(
        ITikConnection connection,
        string userName,
        out long downloadBytes,
        out long uploadBytes,
        out long downloadPackets,
        out long uploadPackets,
        out string? address,
        out string? mac,
        out string? uptime)
    {
        downloadBytes = 0;
        uploadBytes = 0;
        downloadPackets = 0;
        uploadPackets = 0;
        address = null;
        mac = null;
        uptime = null;

        ITikReSentence? row = FindActivePppRow(connection, userName);
        if (row == null)
        {
            return false;
        }

        // RouterOS: bytes = "tx/rx" أو "tx,rx" من منظور الراوتر (الأول تحميل للمشترك).
        if (!ClientMonthlyDownloadPolicy.TryParseSlashPair(
                CoalesceWordCi(row, "bytes", "byte"), out downloadBytes, out uploadBytes))
        {
            // بعض الإصدارات قد تعرض حقولاً منفصلة.
            downloadBytes = ParseLong(CoalesceWordCi(row, "tx-byte", "tx-bytes", "bytes-out"));
            uploadBytes = ParseLong(CoalesceWordCi(row, "rx-byte", "rx-bytes", "bytes-in"));
        }

        if (!ClientMonthlyDownloadPolicy.TryParseSlashPair(
                CoalesceWordCi(row, "packets", "packet"), out downloadPackets, out uploadPackets))
        {
            downloadPackets = ParseLong(CoalesceWordCi(row, "tx-packet", "tx-packets"));
            uploadPackets = ParseLong(CoalesceWordCi(row, "rx-packet", "rx-packets"));
        }

        address = NullIfEmpty(CoalesceWordCi(row, "address", "remote-address"));
        mac = NullIfEmpty(CoalesceWordCi(row, "caller-id", "mac-address"));
        uptime = NullIfEmpty(GetWordCi(row, "uptime"));
        return true;
    }

    private static ITikReSentence? FindActivePppRow(ITikConnection connection, string userName)
    {
        foreach (var rows in EnumeratePppActivePrints(connection))
        {
            var hit = rows.FirstOrDefault(x =>
                string.Equals(GetWordCi(x, "name"), userName, StringComparison.OrdinalIgnoreCase));
            if (hit != null)
            {
                return hit;
            }
        }

        return null;
    }

    private static IEnumerable<IList<ITikReSentence>> EnumeratePppActivePrints(ITikConnection connection)
    {
        // بعض الإصدارات تحتاج stats لإظهار bytes؛ أخرى ترفض المعامل.
        yield return ExecutePrint(connection, "/ppp/active/print", withStats: true);
        yield return ExecutePrint(connection, "/ppp/active/print", withStats: false);
    }

    private static IList<ITikReSentence> ReadActivePppRows(ITikConnection connection)
    {
        foreach (IList<ITikReSentence> rows in EnumeratePppActivePrints(connection))
        {
            if (rows.Count > 0)
            {
                return rows;
            }
        }

        return Array.Empty<ITikReSentence>();
    }

    private static bool TryResolveInterfaceCounters(
        IReadOnlyDictionary<string, (long DownloadBytes, long UploadBytes)> ifaceByName,
        IList<ITikReSentence> interfaces,
        string userName,
        out long downloadBytes,
        out long uploadBytes)
    {
        downloadBytes = 0;
        uploadBytes = 0;
        string[] preferred =
        [
            "<pppoe-" + userName + ">",
            "<" + userName + ">",
            "pppoe-" + userName,
            userName,
        ];

        foreach (string want in preferred)
        {
            if (ifaceByName.TryGetValue(want, out var hit))
            {
                downloadBytes = hit.DownloadBytes;
                uploadBytes = hit.UploadBytes;
                return true;
            }
        }

        string uname = userName.Trim().ToLowerInvariant();
        foreach (ITikReSentence row in interfaces)
        {
            string name = GetWordCi(row, "name");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            string nl = name.ToLowerInvariant();
            string type = GetWordCi(row, "type");
            if (!MikroTikTrafficSnapshotReader.IsSubscriberSession(name, type))
            {
                continue;
            }

            if (nl.Contains(uname, StringComparison.Ordinal)
                || nl.Contains("pppoe-" + uname, StringComparison.Ordinal))
            {
                var mapped = MapInterfaceRow(row);
                downloadBytes = mapped.DownloadBytes;
                uploadBytes = mapped.UploadBytes;
                return true;
            }
        }

        return false;
    }

    private static IList<ITikReSentence> ExecutePrint(ITikConnection connection, string path, bool withStats)
    {
        try
        {
            var cmd = connection.CreateCommand(path);
            if (withStats)
            {
                cmd.AddParameter("stats", "", TikCommandParameterFormat.NameValue);
            }

            return cmd.ExecuteList().ToList();
        }
        catch
        {
            return Array.Empty<ITikReSentence>();
        }
    }

    private static (
        string Name,
        bool Running,
        long DownloadBytes,
        long UploadBytes,
        long DownloadPackets,
        long UploadPackets)? TryFindSubscriberInterface(ITikConnection connection, string userName)
    {
        var rows = ExecuteInterfacePrintWithStats(connection);
        string uname = userName.Trim().ToLowerInvariant();
        string[] preferred =
        [
            "<pppoe-" + userName + ">",
            "<" + userName + ">",
            "pppoe-" + userName,
            userName,
        ];

        foreach (var want in preferred)
        {
            var hit = rows.FirstOrDefault(r =>
                string.Equals(GetWordCi(r, "name"), want, StringComparison.OrdinalIgnoreCase));
            if (hit != null)
            {
                return MapInterfaceRow(hit);
            }
        }

        foreach (var row in rows)
        {
            string name = GetWordCi(row, "name");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            string nl = name.ToLowerInvariant();
            string type = GetWordCi(row, "type");
            if (!MikroTikTrafficSnapshotReader.IsSubscriberSession(name, type))
            {
                continue;
            }

            if (nl.Contains(uname, StringComparison.Ordinal) || nl.Contains("pppoe-" + uname, StringComparison.Ordinal))
            {
                return MapInterfaceRow(row);
            }
        }

        return null;
    }

    private static IList<ITikReSentence> ExecuteInterfacePrintWithStats(ITikConnection connection)
    {
        try
        {
            var cmd = connection.CreateCommand("/interface/print");
            cmd.AddParameter("stats", "yes", TikCommandParameterFormat.NameValue);
            var withStats = cmd.ExecuteList().ToList();
            if (withStats.Count > 0)
            {
                return withStats;
            }
        }
        catch
        {
            // fall through
        }

        return connection.CreateCommand("/interface/print").ExecuteList().ToList();
    }

    private static (
        string Name,
        bool Running,
        long DownloadBytes,
        long UploadBytes,
        long DownloadPackets,
        long UploadPackets) MapInterfaceRow(ITikReSentence row)
    {
        string name = GetWordCi(row, "name");
        bool running = string.Equals(GetWordCi(row, "running"), "true", StringComparison.OrdinalIgnoreCase);

        // على واجهة PPPoE من جهة السيرفر: tx = إلى العميل (تحميل)، rx = من العميل (رفع).
        long downloadBytes = ParseLong(CoalesceWordCi(row, "tx-byte", "tx-bytes"));
        long uploadBytes = ParseLong(CoalesceWordCi(row, "rx-byte", "rx-bytes"));
        long downloadPackets = ParseLong(CoalesceWordCi(row, "tx-packet", "tx-packets"));
        long uploadPackets = ParseLong(CoalesceWordCi(row, "rx-packet", "rx-packets"));
        return (name, running, downloadBytes, uploadBytes, downloadPackets, uploadPackets);
    }

    private static ClientPppSessionReadiness NotReady(string reason) => new()
    {
        SessionOnline = false,
        InterfaceFound = false,
        InterfaceRunning = false,
        BlockReasonAr = reason,
    };

    private static string? NullIfEmpty(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private static string GetWordCi(ITikReSentence row, string key)
    {
        foreach (var kv in row.Words)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return kv.Value ?? "";
            }
        }

        return "";
    }

    private static string CoalesceWordCi(ITikReSentence row, params string[] keys)
    {
        foreach (var key in keys)
        {
            var value = GetWordCi(row, key);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return "";
    }

    private static long ParseLong(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return 0;
        }

        return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}
