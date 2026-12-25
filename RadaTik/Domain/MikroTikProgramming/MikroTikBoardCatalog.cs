namespace RadaTik.Domain.MikroTikProgramming;

public sealed record MikroTikBoardModel(
    string Key,
    string DisplayName,
    int EtherCount,
    int SfpCount,
    int SfpPlusCount,
    int WifiCount,
    WifiPackageKind DefaultWifiPackage);

public sealed class MikroTikInterfaceInventory
{
    public required IReadOnlyList<string> Ethernet { get; init; }
    public required IReadOnlyList<string> Sfp { get; init; }
    public required IReadOnlyList<string> SfpPlus { get; init; }
    public required IReadOnlyList<string> Wireless { get; init; }

    public IEnumerable<string> AllWired => Ethernet.Concat(Sfp).Concat(SfpPlus);
    public IEnumerable<string> All => AllWired.Concat(Wireless);
}

public static class MikroTikBoardCatalog
{
    public const string ManualKey = "manual";

    public static readonly IReadOnlyList<MikroTikBoardModel> Models =
    [
        new("hex", "hEX / RB750Gr3", 5, 0, 0, 0, WifiPackageKind.None),
        new("hex-s", "hEX S", 5, 1, 0, 0, WifiPackageKind.None),
        new("hap-ac2", "hAP ac²", 5, 0, 0, 2, WifiPackageKind.LegacyWireless),
        new("hap-ax2", "hAP ax²", 5, 0, 0, 2, WifiPackageKind.WifiQcom),
        new("rb4011", "RB4011iGS+", 10, 0, 1, 0, WifiPackageKind.None),
        new("rb5009", "RB5009UG+S+", 7, 0, 1, 0, WifiPackageKind.None),
        new("ccr2004-16g", "CCR2004-16G-2S+", 16, 0, 2, 0, WifiPackageKind.None),
        new("ccr2116", "CCR2116-12G-4S+", 12, 0, 4, 0, WifiPackageKind.None),
        new("ccr2216", "CCR2216-1G-12XS-2XQ", 1, 0, 12, 0, WifiPackageKind.None),
        new("rb1100", "RB1100AHx4", 13, 0, 0, 0, WifiPackageKind.None)
    ];

    public static MikroTikBoardModel? Find(string? key) =>
        Models.FirstOrDefault(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));

    public static MikroTikInterfaceInventory BuildInventory(
        string? boardKey,
        int etherCount,
        int sfpCount,
        int sfpPlusCount,
        int wifiCount,
        WifiPackageKind wifiPackage,
        byte routerOsMajor)
    {
        MikroTikBoardModel? model = Find(boardKey);
        int ethers = model?.EtherCount ?? Math.Clamp(etherCount, 1, 48);
        int sfps = model?.SfpCount ?? Math.Clamp(sfpCount, 0, 16);
        int sfpPlus = model?.SfpPlusCount ?? Math.Clamp(sfpPlusCount, 0, 16);
        int wifi = model?.WifiCount ?? Math.Clamp(wifiCount, 0, 8);
        WifiPackageKind package = model?.DefaultWifiPackage ?? wifiPackage;
        if (wifi == 0)
        {
            package = WifiPackageKind.None;
        }
        else if (package == WifiPackageKind.None)
        {
            package = routerOsMajor >= 7 ? WifiPackageKind.WifiWave2 : WifiPackageKind.LegacyWireless;
        }

        return new MikroTikInterfaceInventory
        {
            Ethernet = Enumerable.Range(1, ethers).Select(i => $"ether{i}").ToArray(),
            Sfp = Enumerable.Range(1, sfps).Select(i => $"sfp{i}").ToArray(),
            SfpPlus = Enumerable.Range(1, sfpPlus).Select(i => $"sfp-sfpplus{i}").ToArray(),
            Wireless = wifi == 0
                ? []
                : Enumerable.Range(1, wifi).Select(i => WirelessName(package, i, wifi)).ToArray()
        };
    }

    public static string DefaultWan(MikroTikInterfaceInventory inventory) =>
        inventory.SfpPlus.FirstOrDefault()
        ?? inventory.Sfp.FirstOrDefault()
        ?? inventory.Ethernet.FirstOrDefault()
        ?? "ether1";

    private static string WirelessName(WifiPackageKind package, int index, int total)
    {
        if (package is WifiPackageKind.WifiWave2 or WifiPackageKind.WifiQcom)
        {
            return total == 1 ? "wifi1" : $"wifi{index}";
        }

        return total == 1 ? "wlan1" : $"wlan{index}";
    }
}
