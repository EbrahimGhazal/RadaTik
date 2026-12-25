using System.Globalization;
using Microsoft.Extensions.Options;
using RadaTik.Dtos.Traffic;
using RadaTik.Models;
using RadaTik.Services.MikroTik;
using tik4net;

namespace RadaTik.Services.Traffic;

public sealed class MikroTikTrafficSnapshotReader
{
    private readonly TrafficRateTracker _rateTracker;
    private readonly ITrafficInterfaceCatalogCache _catalogCache;
    private readonly MikroTikConnectionSupport _connections;
    private readonly IOptionsMonitor<TrafficMonitoringOptions> _options;
    private readonly ILogger<MikroTikTrafficSnapshotReader> _logger;

    public MikroTikTrafficSnapshotReader(
        TrafficRateTracker rateTracker,
        ITrafficInterfaceCatalogCache catalogCache,
        MikroTikConnectionSupport connections,
        IOptionsMonitor<TrafficMonitoringOptions> options,
        ILogger<MikroTikTrafficSnapshotReader> logger)
    {
        _rateTracker = rateTracker;
        _catalogCache = catalogCache;
        _connections = connections;
        _options = options;
        _logger = logger;
    }

    private ITikConnection OpenTrafficConnection(MikroTikServer server, bool heavyLoad = false)
    {
        TrafficMonitoringOptions opts = _options.CurrentValue;
        int sendMs = opts.ConnectSendTimeoutMs <= 0
            ? MikroTikConnectionSupport.DefaultSendTimeoutMs
            : opts.ConnectSendTimeoutMs;
        int recvMs = opts.ConnectReceiveTimeoutMs <= 0
            ? MikroTikConnectionSupport.DefaultReceiveTimeoutMs
            : opts.ConnectReceiveTimeoutMs;
        // Dynamic PPPoE catalogs on busy CCRs need a longer window than live uplink polls.
        if (heavyLoad)
        {
            sendMs = Math.Max(sendMs, 25_000);
            recvMs = Math.Max(recvMs, 45_000);
        }

        return _connections.CreateTrafficMonitoringConnection(
            server,
            sendTimeoutMs: sendMs,
            receiveTimeoutMs: recvMs,
            maxRetries: opts.ConnectRetries <= 0 ? 1 : opts.ConnectRetries);
    }

    /// <summary>
    /// Fast catalog for the UI picker: plain /interface/print (no stats, no bridge map).
    /// Excludes dynamic PPPoE by default — those dominate CCR lists and make cold loads take minutes.
    /// </summary>
    public TrafficInterfaceCatalogDto BuildCatalogFast(
        MikroTikServer server,
        bool includeDynamicPppoe = false)
    {
        using var connection = OpenTrafficConnection(server, heavyLoad: includeDynamicPppoe);

        var rows = connection.CreateCommand("/interface/print").ExecuteList().ToList();
        var entries = new List<TrafficInterfaceCatalogEntryDto>(
            Math.Min(rows.Count, includeDynamicPppoe ? 512 : 64));

        foreach (var row in rows)
        {
            var name = CoalesceWordCi(row, "name", "default-name");
            if (string.IsNullOrWhiteSpace(name))
            {
                name = GetWordCi(row, ".id");
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var type = GetWordCi(row, "type");
            if (!includeDynamicPppoe && IsDynamicPppoe(name, type))
            {
                continue;
            }

            entries.Add(new TrafficInterfaceCatalogEntryDto
            {
                Name = name,
                Type = type,
                Running = string.Equals(GetWordCi(row, "running"), "true", StringComparison.OrdinalIgnoreCase),
                IsBridge = type.Contains("bridge", StringComparison.OrdinalIgnoreCase),
            });
        }

        entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        var catalog = new TrafficInterfaceCatalogDto
        {
            ServerId = server.Id,
            ServerName = server.Name ?? $"Server #{server.Id}",
            UpdatedAtUtcIso = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            DynamicPppoeLoaded = includeDynamicPppoe,
            Interfaces = entries,
        };

        _catalogCache.Upsert(
            server.Id,
            catalog.ServerName,
            entries.Select(e => new InterfaceTrafficLineDto
            {
                Name = e.Name,
                Type = e.Type,
                Running = e.Running,
                IsBridge = e.IsBridge,
            }).ToList(),
            dynamicPppoeLoaded: includeDynamicPppoe);

        return catalog;
    }

    /// <summary>
    /// Live snapshot honoring watcher focus: specific interfaces use
    /// <c>/interface/monitor-traffic once</c> (fast); otherwise full non-PPPoE stats print.
    /// </summary>
    public TrafficSnapshotPayload BuildFocusedSnapshot(
        MikroTikServer server,
        int networkId,
        TrafficServerFocus focus,
        string streamKey = "live")
    {
        if (focus.AllInterfaces || focus.InterfaceNames.Count == 0)
        {
            return BuildSnapshot(
                server,
                networkId,
                streamKey,
                includeDynamicPppoe: focus.IncludeDynamicPppoe);
        }

        var utc = DateTime.UtcNow;
        using var connection = OpenTrafficConnection(
            server,
            heavyLoad: focus.IncludeDynamicPppoe || focus.InterfaceNames.Count > 8);

        var metaByName = new Dictionary<string, TrafficInterfaceCatalogEntryDto>(StringComparer.OrdinalIgnoreCase);
        if (_catalogCache.TryGet(server.Id, out var catalog) && catalog != null)
        {
            foreach (var e in catalog.Interfaces)
            {
                metaByName[e.Name] = e;
            }
        }

        var lines = new List<InterfaceTrafficLineDto>(focus.InterfaceNames.Count);
        foreach (var ifaceName in focus.InterfaceNames)
        {
            if (string.IsNullOrWhiteSpace(ifaceName))
            {
                continue;
            }

            try
            {
                var (rxBps, txBps, rxBytes, txBytes, rxPackets, txPackets) =
                    MonitorOnce(connection, ifaceName);
                metaByName.TryGetValue(ifaceName, out var meta);
                lines.Add(new InterfaceTrafficLineDto
                {
                    Name = ifaceName,
                    Type = meta?.Type ?? "",
                    Running = meta?.Running ?? true,
                    IsBridge = meta?.IsBridge ?? false,
                    MemberOfBridge = meta?.MemberOfBridge,
                    RxBytes = rxBytes,
                    TxBytes = txBytes,
                    RxPackets = rxPackets,
                    TxPackets = txPackets,
                    RxBps = rxBps,
                    TxBps = txBps,
                });
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "monitor-traffic failed for {Iface} on server {ServerId}", ifaceName, server.Id);
            }
        }

        lines.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        return new TrafficSnapshotPayload
        {
            NetworkId = networkId,
            ServerId = server.Id,
            ServerName = server.Name,
            UtcIso = utc.ToString("o", CultureInfo.InvariantCulture),
            Interfaces = lines,
        };
    }

    public static string? SuggestUplinkName(IReadOnlyList<TrafficInterfaceCatalogEntryDto> interfaces)
    {
        if (interfaces == null || interfaces.Count == 0)
        {
            return null;
        }

        static int Rank(TrafficInterfaceCatalogEntryDto e)
        {
            var n = (e.Name ?? "").Trim().ToLowerInvariant();
            var t = (e.Type ?? "").Trim().ToLowerInvariant();
            if (n is "ether1" or "eth1" or "wan" or "sfp-sfpplus1") return 0;
            if (n.StartsWith("ether1", StringComparison.Ordinal)) return 1;
            if (t.Contains("bridge") || n.StartsWith("bridge", StringComparison.Ordinal)) return 2;
            if (n.StartsWith("sfp", StringComparison.Ordinal)) return 3;
            if (n.StartsWith("ether", StringComparison.Ordinal)) return 4;
            if (t.Contains("vlan") || n.StartsWith("vlan", StringComparison.Ordinal)) return 5;
            return 100;
        }

        return interfaces
            .Where(i => !IsDynamicPppoe(i.Name, i.Type))
            .OrderBy(i => i.Running ? 0 : 1)
            .ThenBy(Rank)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .Select(i => i.Name)
            .FirstOrDefault();
    }

    public TrafficSnapshotPayload BuildSnapshot(
        MikroTikServer server,
        int networkId,
        string streamKey = "live",
        bool includeDynamicPppoe = false)
    {
        var utc = DateTime.UtcNow;
        using var connection = OpenTrafficConnection(server, heavyLoad: includeDynamicPppoe);

        // Skip bridge port map for non-PPPoE monitoring — it is another full print on busy routers.
        var bridgeMemberOf = includeDynamicPppoe
            ? TryLoadBridgePortMap(connection)
            : new Dictionary<string, string>(StringComparer.Ordinal);

        List<ITikReSentence> rows = ExecuteInterfacePrintWithStatsFallback(connection);
        var lines = new List<InterfaceTrafficLineDto>(Math.Min(rows.Count, 64));
        var skippedPppoe = 0;

        foreach (var row in rows)
        {
            var name = CoalesceWordCi(row, "name", "default-name");
            if (string.IsNullOrWhiteSpace(name))
            {
                name = GetWordCi(row, ".id");
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var type = GetWordCi(row, "type");
            if (!includeDynamicPppoe && IsDynamicPppoe(name, type))
            {
                skippedPppoe++;
                continue;
            }

            var running = string.Equals(GetWordCi(row, "running"), "true", StringComparison.OrdinalIgnoreCase);
            var rx = ParseLong(GetWordCi(row, "rx-byte"));
            var tx = ParseLong(GetWordCi(row, "tx-byte"));
            var rxPackets = ParseLong(CoalesceWordCi(row, "rx-packet", "rx-packets"));
            var txPackets = ParseLong(CoalesceWordCi(row, "tx-packet", "tx-packets"));
            var (rxBps, txBps) = _rateTracker.UpdateAndComputeRates(server.Id, name, rx, tx, utc, streamKey);
            var isBridge = type.Contains("bridge", StringComparison.OrdinalIgnoreCase);
            bridgeMemberOf.TryGetValue(name, out var memberOf);

            lines.Add(new InterfaceTrafficLineDto
            {
                Name = name,
                Type = type,
                Running = running,
                IsBridge = isBridge,
                MemberOfBridge = string.IsNullOrWhiteSpace(memberOf) ? null : memberOf,
                RxBytes = rx,
                TxBytes = tx,
                RxPackets = rxPackets,
                TxPackets = txPackets,
                RxBps = rxBps,
                TxBps = txBps,
            });
        }

        if (skippedPppoe > 0)
        {
            _logger.LogDebug(
                "Skipped {Count} dynamic PPPoE interfaces for server {ServerId} (stream={Stream})",
                skippedPppoe,
                server.Id,
                streamKey);
        }

        lines.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        var payload = new TrafficSnapshotPayload
        {
            NetworkId = networkId,
            ServerId = server.Id,
            ServerName = server.Name,
            UtcIso = utc.ToString("o", CultureInfo.InvariantCulture),
            Interfaces = lines,
        };

        _catalogCache.Upsert(server.Id, server.Name ?? $"Server #{server.Id}", lines);
        return payload;
    }

    public static bool IsDynamicPppoe(string name, string? type)
    {
        // Dynamic subscriber sessions only — exclude the router's own pppoe-out WAN uplink.
        return IsSubscriberSession(name, type);
    }

    /// <summary>
    /// Connected subscriber session. Excludes the router's own pppoe-out uplink.
    /// </summary>
    public static bool IsSubscriberSession(string name, string? type)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var n = name.Trim();
        if (n.Contains("<pppoe-", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(type) &&
            type.Contains("pppoe-in", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (n.StartsWith("pppoe-out", StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrWhiteSpace(type) &&
             type.Contains("pppoe-out", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return n.StartsWith("pppoe-", StringComparison.OrdinalIgnoreCase);
    }

    private Dictionary<string, string> TryLoadBridgePortMap(ITikConnection connection)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var tryCommands = new[] { "/interface/bridge/port/print", "/interface bridge port print" };
        foreach (var path in tryCommands)
        {
            try
            {
                var cmd = connection.CreateCommand(path);
                foreach (var row in cmd.ExecuteList())
                {
                    var iface = GetSafeValue(row, "interface");
                    var bridge = GetSafeValue(row, "bridge");
                    if (!string.IsNullOrWhiteSpace(iface) && !string.IsNullOrWhiteSpace(bridge))
                    {
                        map[iface] = bridge;
                    }
                }

                return map;
            }
            catch (TikNoSuchCommandException ex)
            {
                _logger.LogDebug(ex, "Bridge port list not available via {Path}", path);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Bridge port list failed for {Path}", path);
            }
        }

        return map;
    }

    private (double RxBps, double TxBps, long RxBytes, long TxBytes, long RxPackets, long TxPackets) MonitorOnce(
        ITikConnection connection,
        string interfaceName)
    {
        var cmd = connection.CreateCommand("/interface/monitor-traffic");
        cmd.AddParameter("interface", interfaceName, TikCommandParameterFormat.NameValue);
        cmd.AddParameter("once", "", TikCommandParameterFormat.NameValue);
        var row = cmd.ExecuteList().FirstOrDefault();
        if (row == null)
        {
            return (0, 0, 0, 0, 0, 0);
        }

        double rxBps = ParseDouble(CoalesceWordCi(row, "rx-bits-per-second", "rx-bits-per-second"));
        double txBps = ParseDouble(CoalesceWordCi(row, "tx-bits-per-second", "tx-bits-per-second"));
        long rxBytes = ParseLong(CoalesceWordCi(row, "rx-byte", "rx-bytes"));
        long txBytes = ParseLong(CoalesceWordCi(row, "tx-byte", "tx-bytes"));
        long rxPackets = ParseLong(CoalesceWordCi(row, "rx-packet", "rx-packets"));
        long txPackets = ParseLong(CoalesceWordCi(row, "tx-packet", "tx-packets"));
        return (Math.Max(0, rxBps), Math.Max(0, txBps), rxBytes, txBytes, rxPackets, txPackets);
    }

    private List<ITikReSentence> ExecuteInterfacePrintWithStatsFallback(ITikConnection connection)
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

            _logger.LogWarning(
                "interface/print with =stats=yes returned 0 rows; falling back to plain print (no byte/packet stats).");
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "interface/print with stats failed; retrying without stats");
        }

        return connection.CreateCommand("/interface/print").ExecuteList().ToList();
    }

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
            var v = GetWordCi(row, key);
            if (!string.IsNullOrWhiteSpace(v))
            {
                return v;
            }
        }

        return "";
    }

    private static string GetSafeValue(ITikReSentence row, string key) => GetWordCi(row, key);

    private static long ParseLong(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return 0;
        }

        return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    private static double ParseDouble(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return 0;
        }

        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}
