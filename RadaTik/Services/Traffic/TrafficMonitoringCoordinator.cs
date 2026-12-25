namespace RadaTik.Services.Traffic;

public sealed class TrafficMonitoringCoordinator : ITrafficMonitoringCoordinator
{
    private readonly object _gate = new();
    private readonly Dictionary<(int NetworkId, int ServerId), int> _refByKey = new();
    private readonly Dictionary<string, HashSet<(int NetworkId, int ServerId)>> _keysByConnection = new();
    private readonly Dictionary<string, Dictionary<(int NetworkId, int ServerId), TrafficServerFocus>> _focusByConnection =
        new(StringComparer.Ordinal);

    public void RegisterClient(string connectionId, (int networkId, int serverId) key)
    {
        lock (_gate)
        {
            if (!_keysByConnection.TryGetValue(connectionId, out var set))
            {
                set = new HashSet<(int NetworkId, int ServerId)>();
                _keysByConnection[connectionId] = set;
            }

            if (!set.Add(key))
            {
                return;
            }

            _refByKey.TryGetValue(key, out var n);
            _refByKey[key] = n + 1;

            // Default focus: all non-PPPoE interfaces until the client narrows selection.
            if (!_focusByConnection.TryGetValue(connectionId, out var map))
            {
                map = new Dictionary<(int NetworkId, int ServerId), TrafficServerFocus>();
                _focusByConnection[connectionId] = map;
            }

            map[key] = new TrafficServerFocus { AllInterfaces = true, IncludeDynamicPppoe = false };
        }
    }

    public void UnregisterClient(string connectionId, (int networkId, int serverId) key)
    {
        lock (_gate)
        {
            if (!_keysByConnection.TryGetValue(connectionId, out var set))
            {
                return;
            }

            if (!set.Remove(key))
            {
                return;
            }

            if (_focusByConnection.TryGetValue(connectionId, out var map))
            {
                map.Remove(key);
                if (map.Count == 0)
                {
                    _focusByConnection.Remove(connectionId);
                }
            }

            if (set.Count == 0)
            {
                _keysByConnection.Remove(connectionId);
            }

            DecrementKey(key);
        }
    }

    public void UnregisterAllForConnection(string connectionId)
    {
        lock (_gate)
        {
            if (!_keysByConnection.TryGetValue(connectionId, out var set))
            {
                return;
            }

            _keysByConnection.Remove(connectionId);
            _focusByConnection.Remove(connectionId);
            foreach (var key in set)
            {
                DecrementKey(key);
            }
        }
    }

    public void SetFocus(
        string connectionId,
        (int networkId, int serverId) key,
        bool allInterfaces,
        IReadOnlyList<string>? interfaceNames,
        bool includeDynamicPppoe = false)
    {
        lock (_gate)
        {
            if (!_keysByConnection.TryGetValue(connectionId, out var set) || !set.Contains(key))
            {
                return;
            }

            if (!_focusByConnection.TryGetValue(connectionId, out var map))
            {
                map = new Dictionary<(int NetworkId, int ServerId), TrafficServerFocus>();
                _focusByConnection[connectionId] = map;
            }

            var names = (interfaceNames ?? Array.Empty<string>())
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(32)
                .ToList();

            bool wantsPppoe = includeDynamicPppoe
                || names.Any(n => MikroTikTrafficSnapshotReader.IsDynamicPppoe(n, null));

            map[key] = new TrafficServerFocus
            {
                AllInterfaces = allInterfaces || names.Count == 0,
                InterfaceNames = allInterfaces || names.Count == 0 ? Array.Empty<string>() : names,
                IncludeDynamicPppoe = wantsPppoe,
            };
        }
    }

    public IReadOnlyCollection<(int NetworkId, int ServerId)> GetActiveTargets()
    {
        lock (_gate)
        {
            return _refByKey.Where(kv => kv.Value > 0).Select(kv => kv.Key).ToArray();
        }
    }

    public TrafficServerFocus GetFocusFor((int networkId, int serverId) key)
    {
        lock (_gate)
        {
            var anyAll = false;
            var includePppoe = false;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var map in _focusByConnection.Values)
            {
                if (!map.TryGetValue(key, out var focus))
                {
                    continue;
                }

                if (focus.IncludeDynamicPppoe)
                {
                    includePppoe = true;
                }

                if (focus.AllInterfaces)
                {
                    anyAll = true;
                    continue;
                }

                foreach (var n in focus.InterfaceNames)
                {
                    names.Add(n);
                }
            }

            if (anyAll || names.Count == 0)
            {
                // Another viewer may still be focused on a PPPoE session; keep those sessions
                // in the full print so named focus is not silently zeroed by a peer «all».
                var forcePppoe = includePppoe ||
                    names.Any(n => MikroTikTrafficSnapshotReader.IsSubscriberSession(n, null));
                return new TrafficServerFocus
                {
                    AllInterfaces = true,
                    IncludeDynamicPppoe = forcePppoe,
                };
            }

            return new TrafficServerFocus
            {
                AllInterfaces = false,
                InterfaceNames = names.Take(32).ToList(),
                IncludeDynamicPppoe = includePppoe,
            };
        }
    }

    private void DecrementKey((int NetworkId, int ServerId) key)
    {
        if (!_refByKey.TryGetValue(key, out var n))
        {
            return;
        }

        n--;
        if (n <= 0)
        {
            _refByKey.Remove(key);
        }
        else
        {
            _refByKey[key] = n;
        }
    }
}
