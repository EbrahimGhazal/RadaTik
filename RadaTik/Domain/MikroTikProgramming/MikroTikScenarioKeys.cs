namespace RadaTik.Domain.MikroTikProgramming;

public static class MikroTikScenarioKeys
{
    public const string BasicNat = "basic-nat";
    public const string WifiRouter = "wifi-router";
    public const string OfficeVlans = "office-vlans";
    public const string PppoeServer = "pppoe-server";
    public const string MultiPppoe = "multi-pppoe";
    public const string Hotspot = "hotspot";
    public const string IspEdge = "isp-edge";
    public const string CapsMan = "capsman";
    public const string Custom = "custom";

    public static readonly IReadOnlyList<string> All =
    [
        PppoeServer,
        Hotspot,
        IspEdge,
        BasicNat,
        WifiRouter,
        OfficeVlans,
        MultiPppoe,
        CapsMan,
        Custom
    ];

    public static bool IsKnown(string? key) =>
        !string.IsNullOrWhiteSpace(key) && All.Contains(key.Trim(), StringComparer.OrdinalIgnoreCase);
}
