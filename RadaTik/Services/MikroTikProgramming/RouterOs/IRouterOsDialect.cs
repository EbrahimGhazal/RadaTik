using RadaTik.Domain.MikroTikProgramming;

namespace RadaTik.Services.MikroTikProgramming.RouterOs;

public interface IRouterOsDialect
{
    byte Major { get; }
    string WirelessMenu(WifiPackageKind package);
    void AddPppoeServer(RouterOsScriptBuilder script, PppoeIntent pppoe);
    void AddWirelessNetwork(RouterOsScriptBuilder script, WifiSsidIntent wifi, WifiPackageKind package);
    void AddCapsMan(RouterOsScriptBuilder script, CapsManIntent caps, WifiPackageKind package);
}

public sealed class RouterOs6Dialect : IRouterOsDialect
{
    public byte Major => 6;

    public string WirelessMenu(WifiPackageKind package) => "/interface wireless";

    public void AddPppoeServer(RouterOsScriptBuilder script, PppoeIntent pppoe)
    {
        string iface = RouterOsText.Name(pppoe.ServerInterface, "bridge-subscribers");
        string service = RouterOsText.Name(pppoe.ServiceName, "radatik-pppoe");
        string command =
            $"/interface pppoe-server server add service-name={service} interface={iface} " +
            $"authentication={pppoe.Authentication} one-session-per-host={(pppoe.OneSessionPerHost ? "yes" : "no")} " +
            $"default-profile={RouterOsText.Name(pppoe.Profiles.FirstOrDefault()?.Name, "default")} " +
            $"max-mtu=1480 max-mru=1480 keepalive-timeout=30 disabled=no " +
            $"comment={RouterOsText.Quote("RADATIK:pppoe-server")}";
        script.AddIfMissing($"/interface pppoe-server server find service-name={service}", command);
    }

    public void AddWirelessNetwork(RouterOsScriptBuilder script, WifiSsidIntent wifi, WifiPackageKind package)
    {
        string iface = RouterOsText.Name(wifi.Interface, "wlan1");
        script.Line($"/interface wireless set {iface} mode=ap-bridge ssid={RouterOsText.Quote(wifi.Ssid)} disabled=no comment={RouterOsText.Quote("RADATIK:wifi")}");
        script.Line($"/interface wireless security-profiles set [find default=yes] authentication-types=wpa2-psk mode=dynamic-keys wpa2-pre-shared-key={RouterOsText.Quote(RouterOsText.PlaceholderSecret(wifi.Passphrase))}");
    }

    public void AddCapsMan(RouterOsScriptBuilder script, CapsManIntent caps, WifiPackageKind package)
    {
        script.Line("/caps-man manager set enabled=yes");
        script.AddIfMissing(
            "/caps-man configuration find name=radatik-cfg",
            $"/caps-man configuration add name=radatik-cfg ssid={RouterOsText.Quote(caps.Ssid)} country=no_country_set comment={RouterOsText.Quote("RADATIK:capsman-cfg")}");
        script.AddIfMissing(
            "/caps-man security find name=radatik-sec",
            $"/caps-man security add name=radatik-sec authentication-types=wpa2-psk encryption=aes-ccm passphrase={RouterOsText.Quote(RouterOsText.PlaceholderSecret(caps.Passphrase))} comment={RouterOsText.Quote("RADATIK:capsman-sec")}");
        script.AddIfMissing(
            "/caps-man provisioning find action=create-dynamic-enabled",
            $"/caps-man provisioning add action=create-dynamic-enabled master-configuration=radatik-cfg name-format=prefix-identity comment={RouterOsText.Quote("RADATIK:capsman-prov")}");
    }
}

public sealed class RouterOs7Dialect : IRouterOsDialect
{
    public byte Major => 7;

    public string WirelessMenu(WifiPackageKind package) =>
        package is WifiPackageKind.WifiQcom or WifiPackageKind.WifiWave2
            ? "/interface wifi"
            : "/interface wireless";

    public void AddPppoeServer(RouterOsScriptBuilder script, PppoeIntent pppoe)
    {
        string iface = RouterOsText.Name(pppoe.ServerInterface, "bridge-subscribers");
        string service = RouterOsText.Name(pppoe.ServiceName, "radatik-pppoe");
        string profile = RouterOsText.Name(pppoe.Profiles.FirstOrDefault()?.Name, "default");
        string command =
            $"/interface pppoe-server server add service-name={service} interface={iface} " +
            $"authentication={pppoe.Authentication} one-session-per-host={(pppoe.OneSessionPerHost ? "yes" : "no")} " +
            $"default-profile={profile} max-mtu=1480 max-mru=1480 keepalive-timeout=30 disabled=no " +
            $"comment={RouterOsText.Quote("RADATIK:pppoe-server")}";
        script.AddIfMissing($"/interface pppoe-server server find service-name={service}", command);
    }

    public void AddWirelessNetwork(RouterOsScriptBuilder script, WifiSsidIntent wifi, WifiPackageKind package)
    {
        string iface = RouterOsText.Name(wifi.Interface, package == WifiPackageKind.LegacyWireless ? "wlan1" : "wifi1");
        if (package is WifiPackageKind.WifiQcom or WifiPackageKind.WifiWave2)
        {
            script.Line($"/interface wifi set {iface} configuration.mode=ap configuration.ssid={RouterOsText.Quote(wifi.Ssid)} security.authentication-types=wpa2-psk security.passphrase={RouterOsText.Quote(RouterOsText.PlaceholderSecret(wifi.Passphrase))} disabled=no comment={RouterOsText.Quote("RADATIK:wifi")}");
            return;
        }

        script.Line($"/interface wireless set {iface} mode=ap-bridge ssid={RouterOsText.Quote(wifi.Ssid)} disabled=no comment={RouterOsText.Quote("RADATIK:wifi")}");
        script.Line($"/interface wireless security-profiles set [find default=yes] authentication-types=wpa2-psk mode=dynamic-keys wpa2-pre-shared-key={RouterOsText.Quote(RouterOsText.PlaceholderSecret(wifi.Passphrase))}");
    }

    public void AddCapsMan(RouterOsScriptBuilder script, CapsManIntent caps, WifiPackageKind package)
    {
        if (package is WifiPackageKind.WifiQcom or WifiPackageKind.WifiWave2)
        {
            script.Line("/interface wifi capsman set enabled=yes");
            script.AddIfMissing(
                "/interface wifi configuration find name=radatik-cfg",
                $"/interface wifi configuration add name=radatik-cfg mode=ap ssid={RouterOsText.Quote(caps.Ssid)} security.authentication-types=wpa2-psk security.passphrase={RouterOsText.Quote(RouterOsText.PlaceholderSecret(caps.Passphrase))} comment={RouterOsText.Quote("RADATIK:capsman-cfg")}");
            script.AddIfMissing(
                "/interface wifi provisioning find action=create-dynamic-enabled",
                $"/interface wifi provisioning add action=create-dynamic-enabled master-configuration=radatik-cfg comment={RouterOsText.Quote("RADATIK:capsman-prov")}");
            return;
        }

        new RouterOs6Dialect().AddCapsMan(script, caps, package);
    }
}

public static class RouterOsDialectFactory
{
    public static IRouterOsDialect For(byte major) =>
        major <= 6 ? new RouterOs6Dialect() : new RouterOs7Dialect();
}
