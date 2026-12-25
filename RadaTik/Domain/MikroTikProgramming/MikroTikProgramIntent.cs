namespace RadaTik.Domain.MikroTikProgramming;

public sealed class WanLinkIntent
{
    public string Name { get; set; } = "WAN1";
    public string Interface { get; set; } = "ether1";
    public WanAddressingMode Mode { get; set; } = WanAddressingMode.DhcpClient;
    public string? AddressCidr { get; set; }
    public string? Gateway { get; set; }
    public string? PppoeUser { get; set; }
    public string? PppoePassword { get; set; }
}

public sealed class SpeedProfileIntent
{
    public string Name { get; set; } = string.Empty;
    public string RateLimit { get; set; } = "10M/10M";
    public string? LocalAddress { get; set; }
    public string? RemotePool { get; set; }
    public bool OnlyOne { get; set; } = true;
}

public sealed class VlanIntent
{
    public int VlanId { get; set; } = 10;
    public string Name { get; set; } = "staff";
    public string GatewayCidr { get; set; } = "192.168.10.1/24";
    public string PoolRange { get; set; } = "192.168.10.10-192.168.10.254";
    public List<string> AccessPorts { get; set; } = [];
}

public sealed class WifiSsidIntent
{
    public string Ssid { get; set; } = "RadaTik";
    public string Passphrase { get; set; } = "CHANGE-ME";
    public string Interface { get; set; } = "wlan1";
    public bool Isolated { get; set; }
    public int? VlanId { get; set; }
}

public sealed class PppoeIntent
{
    public string ServiceName { get; set; } = "radatik-pppoe";
    public string ServerInterface { get; set; } = "bridge-subscribers";
    public string PoolName { get; set; } = "pppoe-pool";
    public string PoolRange { get; set; } = "10.10.10.10-10.10.10.250";
    public string LocalAddress { get; set; } = "10.10.10.1";
    public string SubscriberCidr { get; set; } = "10.10.10.0/24";
    public string DnsServers { get; set; } = "1.1.1.1,8.8.8.8";
    public bool OneSessionPerHost { get; set; } = true;
    public string Authentication { get; set; } = "pap,chap,mschap1,mschap2";
    public bool UseRadius { get; set; }
    public List<SpeedProfileIntent> Profiles { get; set; } = [];
}

public sealed class HotspotIntent
{
    public string ServerName { get; set; } = "radatik-hotspot";
    public string Interface { get; set; } = "bridge-hotspot";
    public string GatewayCidr { get; set; } = "10.20.20.1/24";
    public string PoolName { get; set; } = "hotspot-pool";
    public string PoolRange { get; set; } = "10.20.20.10-10.20.20.250";
    public string DnsName { get; set; } = "hotspot.radatik.local";
    public string UserProfile { get; set; } = "hs-default";
    public string RateLimit { get; set; } = "5M/5M";
    public int SharedUsers { get; set; } = 1;
    public string ThemeKey { get; set; } = "teal-clean";
    public bool UseRadius { get; set; }
}

public sealed class RadiusIntent
{
    public string Address { get; set; } = string.Empty;
    public int AuthPort { get; set; } = 1812;
    public int AccountingPort { get; set; } = 1813;
    public string Secret { get; set; } = "CHANGE-ME";
    public string Service { get; set; } = "ppp,hotspot";
}

public sealed class MultiPppoeIntent
{
    public string ParentInterface { get; set; } = "ether2";
    public int SessionCount { get; set; } = 2;
    public string NamePrefix { get; set; } = "wan-pppoe";
}

public sealed class CapsManIntent
{
    public string ManagerInterface { get; set; } = "bridge-lan";
    public string Ssid { get; set; } = "RadaTik-CAP";
    public string Passphrase { get; set; } = "CHANGE-ME";
    public string ChannelBand { get; set; } = "2ghz-g/n";
}

public sealed class MikroTikProgramIntent
{
    public string ScenarioKey { get; set; } = MikroTikScenarioKeys.PppoeServer;
    public string Title { get; set; } = string.Empty;
    public string BoardKey { get; set; } = "rb4011";
    public string BoardModel { get; set; } = "RB4011iGS+";
    public int EtherCount { get; set; } = 10;
    public int SfpCount { get; set; }
    public int SfpPlusCount { get; set; } = 1;
    public int WifiCount { get; set; }
    public WifiPackageKind WifiPackage { get; set; } = WifiPackageKind.None;
    public byte RouterOsMajor { get; set; } = 7;
    public MikroTikProgramTargetMode TargetMode { get; set; } = MikroTikProgramTargetMode.Fresh;
    public MikroTikProgramWorkMode WorkMode { get; set; } = MikroTikProgramWorkMode.FullBuild;
    public string Identity { get; set; } = "RadaTik-GW";
    public string TimeZone { get; set; } = "Asia/Damascus";
    public string DnsServers { get; set; } = "1.1.1.1,8.8.8.8";
    public string LanBridge { get; set; } = "bridge-lan";
    public string LanCidr { get; set; } = "192.168.88.1/24";
    public string LanPoolRange { get; set; } = "192.168.88.10-192.168.88.254";
    public string ManagementCidr { get; set; } = "192.168.88.0/24";
    public List<string> LanPorts { get; set; } = [];
    public List<WanLinkIntent> Wans { get; set; } = [];
    public PppoeIntent Pppoe { get; set; } = new();
    public HotspotIntent Hotspot { get; set; } = new();
    public RadiusIntent Radius { get; set; } = new();
    public List<VlanIntent> Vlans { get; set; } = [];
    public List<WifiSsidIntent> WifiNetworks { get; set; } = [];
    public MultiPppoeIntent MultiPppoe { get; set; } = new();
    public CapsManIntent CapsMan { get; set; } = new();
    public SpeedEnforcementMode SpeedMode { get; set; } = SpeedEnforcementMode.PppProfileRateLimit;
    public bool EnableHotspot { get; set; }
    public bool EnablePppoe { get; set; } = true;
    public bool EnableWifi { get; set; }
    public bool EnableVlans { get; set; }
    public bool EnableRadius { get; set; }
    public bool EnableHardening { get; set; } = true;
    public bool ImportCompanyProfiles { get; set; } = true;
    public string SiteKind { get; set; } = "isp-tower";
    public string? CustomNotes { get; set; }
}
