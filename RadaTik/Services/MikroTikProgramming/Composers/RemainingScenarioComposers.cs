using RadaTik.Domain.MikroTikProgramming;
using RadaTik.Services.MikroTikProgramming.RouterOs;

namespace RadaTik.Services.MikroTikProgramming.Composers;

public interface IScenarioScriptComposer
{
    string ScenarioKey { get; }
    void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IRouterOsDialect dialect);
}

public sealed class PppoeScenarioComposer : IScenarioScriptComposer
{
    public string ScenarioKey => MikroTikScenarioKeys.PppoeServer;

    public void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IRouterOsDialect dialect)
    {
        var foundation = new IspFoundationComposer();
        foundation.ComposeHeader(script, intent);
        foundation.ComposeSystem(script, intent);
        foundation.ComposeInterfaceLists(script, intent);
        foundation.ComposeWan(script, intent);
        new PppoeServerComposer().Compose(script, intent, dialect);
        foundation.ComposeRadius(script, intent);
        foundation.ComposeNatAndFirewall(script, intent, intent.Pppoe.SubscriberCidr);
        foundation.ComposeHardening(script, intent);
    }
}

public sealed class HotspotScenarioComposer : IScenarioScriptComposer
{
    public string ScenarioKey => MikroTikScenarioKeys.Hotspot;

    public void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IRouterOsDialect dialect)
    {
        var foundation = new IspFoundationComposer();
        foundation.ComposeHeader(script, intent);
        foundation.ComposeSystem(script, intent);
        foundation.ComposeInterfaceLists(script, intent);
        foundation.ComposeWan(script, intent);
        new HotspotComposer().Compose(script, intent);
        foundation.ComposeRadius(script, intent);
        foundation.ComposeNatAndFirewall(script, intent, ToNetwork(intent.Hotspot.GatewayCidr));
        foundation.ComposeHardening(script, intent);
    }

    private static string ToNetwork(string cidr)
    {
        string[] parts = cidr.Split('/');
        string[] oct = parts[0].Split('.');
        return oct.Length == 4 && parts.Length == 2 ? $"{oct[0]}.{oct[1]}.{oct[2]}.0/{parts[1]}" : cidr;
    }
}

public sealed class IspEdgeScenarioComposer : IScenarioScriptComposer
{
    public string ScenarioKey => MikroTikScenarioKeys.IspEdge;

    public void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IRouterOsDialect dialect)
    {
        var foundation = new IspFoundationComposer();
        foundation.ComposeHeader(script, intent);
        foundation.ComposeSystem(script, intent);
        foundation.ComposeInterfaceLists(script, intent);
        foundation.ComposeWan(script, intent);
        new PppoeServerComposer().Compose(script, intent, dialect);
        new HotspotComposer().Compose(script, intent);
        foundation.ComposeRadius(script, intent);
        foundation.ComposeNatAndFirewall(
            script,
            intent,
            intent.Pppoe.SubscriberCidr,
            RouterOsText.NetworkCidr(intent.Hotspot.GatewayCidr));
        foundation.ComposeHardening(script, intent);
    }
}

public sealed class BasicNatScenarioComposer : IScenarioScriptComposer
{
    public string ScenarioKey => MikroTikScenarioKeys.BasicNat;

    public void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IRouterOsDialect dialect)
    {
        var foundation = new IspFoundationComposer();
        foundation.ComposeHeader(script, intent);
        foundation.ComposeSystem(script, intent);
        foundation.ComposeInterfaceLists(script, intent);
        foundation.ComposeWan(script, intent);
        foundation.ComposeLanBridge(script, intent, intent.LanBridge, LanPorts(intent));
        foundation.ComposeLanAddressing(script, intent.LanBridge, intent.LanCidr, "lan-pool", intent.LanPoolRange);
        foundation.ComposeNatAndFirewall(script, intent);
        foundation.ComposeHardening(script, intent);
    }

    internal static IEnumerable<string> LanPorts(MikroTikProgramIntent intent)
    {
        if (intent.LanPorts.Count > 0)
        {
            return intent.LanPorts;
        }

        MikroTikInterfaceInventory inventory = MikroTikBoardCatalog.BuildInventory(
            intent.BoardKey, intent.EtherCount, intent.SfpCount, intent.SfpPlusCount,
            intent.WifiCount, intent.WifiPackage, intent.RouterOsMajor);
        HashSet<string> wan = intent.Wans.Select(w => w.Interface).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return inventory.Ethernet.Where(p => !wan.Contains(p));
    }
}

public sealed class WifiRouterScenarioComposer : IScenarioScriptComposer
{
    public string ScenarioKey => MikroTikScenarioKeys.WifiRouter;

    public void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IRouterOsDialect dialect)
    {
        new BasicNatScenarioComposer().Compose(script, intent, dialect);
        script.Section("الشبكات اللاسلكية");
        IEnumerable<WifiSsidIntent> networks = intent.WifiNetworks.Count > 0
            ? intent.WifiNetworks
            : DefaultWifi(intent);
        foreach (WifiSsidIntent wifi in networks)
        {
            dialect.AddWirelessNetwork(script, wifi, intent.WifiPackage);
            if (wifi.Isolated)
            {
                script.Comment($"اعزل عملاء {wifi.Ssid} عبر VLAN أو جسر مستقل إن لزم.");
            }
        }
    }

    private static IEnumerable<WifiSsidIntent> DefaultWifi(MikroTikProgramIntent intent)
    {
        MikroTikInterfaceInventory inventory = MikroTikBoardCatalog.BuildInventory(
            intent.BoardKey, intent.EtherCount, intent.SfpCount, intent.SfpPlusCount,
            Math.Max(1, intent.WifiCount), intent.WifiPackage, intent.RouterOsMajor);
        return inventory.Wireless.Select(iface => new WifiSsidIntent { Interface = iface, Ssid = "RadaTik-" + iface });
    }
}

public sealed class OfficeVlansScenarioComposer : IScenarioScriptComposer
{
    public string ScenarioKey => MikroTikScenarioKeys.OfficeVlans;

    public void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IRouterOsDialect dialect)
    {
        var foundation = new IspFoundationComposer();
        foundation.ComposeHeader(script, intent);
        foundation.ComposeSystem(script, intent);
        foundation.ComposeInterfaceLists(script, intent);
        foundation.ComposeWan(script, intent);
        ComposeVlanFabric(script, intent, foundation);
        foundation.ComposeNatAndFirewall(script, intent);
        foundation.ComposeHardening(script, intent);
    }

    public void ComposeVlanFabric(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IspFoundationComposer foundation)
    {
        string bridge = RouterOsText.Name(intent.LanBridge, "bridge-lan");
        script.Section("جسر VLAN filtering");
        script.AddIfMissing($"/interface bridge find name={bridge}",
            $"/interface bridge add name={bridge} vlan-filtering=yes comment=\"RADATIK:vlan-bridge\"");

        IReadOnlyList<VlanIntent> vlans = intent.Vlans.Count > 0
            ? intent.Vlans
            :
            [
                new VlanIntent { VlanId = 10, Name = "staff", GatewayCidr = "192.168.10.1/24", PoolRange = "192.168.10.10-192.168.10.254" },
                new VlanIntent { VlanId = 20, Name = "guest", GatewayCidr = "192.168.20.1/24", PoolRange = "192.168.20.10-192.168.20.254" }
            ];

        foreach (VlanIntent vlan in vlans)
        {
            string vlanName = RouterOsText.Name(vlan.Name, "vlan" + vlan.VlanId);
            script.AddIfMissing($"/interface vlan find name={vlanName}",
                $"/interface vlan add name={vlanName} vlan-id={vlan.VlanId} interface={bridge} comment=\"RADATIK:vlan\"");
            foreach (string port in vlan.AccessPorts)
            {
                script.AddIfMissing($"/interface bridge port find interface={port}",
                    $"/interface bridge port add bridge={bridge} interface={port} pvid={vlan.VlanId} comment=\"RADATIK:vlan-access\"");
            }

            foundation.ComposeLanAddressing(script, vlanName, vlan.GatewayCidr, vlanName + "-pool", vlan.PoolRange);
            script.AddIfMissing($"/interface list member find list=LAN interface={vlanName}",
                $"/interface list member add list=LAN interface={vlanName} comment=\"RADATIK:vlan-lan\"");
        }
    }
}

public sealed class MultiPppoeScenarioComposer : IScenarioScriptComposer
{
    public string ScenarioKey => MikroTikScenarioKeys.MultiPppoe;

    public void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IRouterOsDialect dialect)
    {
        var foundation = new IspFoundationComposer();
        foundation.ComposeHeader(script, intent);
        foundation.ComposeSystem(script, intent);
        script.Section("جلسات PPPoE متعددة عبر macvlan");
        script.Comment("كل جلسة تحتاج عنوان MAC فريداً. راجع الواجهة الأم قبل الاستيراد.");
        int count = Math.Clamp(intent.MultiPppoe.SessionCount, 1, 16);
        string parent = intent.MultiPppoe.ParentInterface;
        for (int i = 1; i <= count; i++)
        {
            string macvlan = $"macvlan-pppoe{i}";
            string client = $"{RouterOsText.Name(intent.MultiPppoe.NamePrefix, "wan-pppoe")}{i}";
            script.AddIfMissing($"/interface macvlan find name={macvlan}",
                $"/interface macvlan add name={macvlan} interface={parent} comment=\"RADATIK:macvlan\"");
            script.AddIfMissing($"/interface pppoe-client find name={client}",
                $"/interface pppoe-client add name={client} interface={macvlan} user=CHANGE-ME password=CHANGE-ME add-default-route=no disabled=no comment=\"RADATIK:multi-pppoe\"");
        }
    }
}

public sealed class CapsManScenarioComposer : IScenarioScriptComposer
{
    public string ScenarioKey => MikroTikScenarioKeys.CapsMan;

    public void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IRouterOsDialect dialect)
    {
        new BasicNatScenarioComposer().Compose(script, intent, dialect);
        script.Section("CAPsMAN");
        dialect.AddCapsMan(script, intent.CapsMan, intent.WifiPackage);
        script.Comment("اربط نقاط الوصول كعملاء CAP من داخل MikroTik بعد ظهورها.");
    }
}

public sealed class CustomScenarioComposer : IScenarioScriptComposer
{
    public string ScenarioKey => MikroTikScenarioKeys.Custom;

    public void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IRouterOsDialect dialect)
    {
        var foundation = new IspFoundationComposer();
        foundation.ComposeHeader(script, intent);
        foundation.ComposeSystem(script, intent);
        foundation.ComposeInterfaceLists(script, intent);
        foundation.ComposeWan(script, intent);

        if (intent.EnableVlans)
        {
            new OfficeVlansScenarioComposer().ComposeVlanFabric(script, intent, foundation);
        }
        else
        {
            foundation.ComposeLanBridge(script, intent, intent.LanBridge, BasicNatScenarioComposer.LanPorts(intent));
            foundation.ComposeLanAddressing(script, intent.LanBridge, intent.LanCidr, "lan-pool", intent.LanPoolRange);
        }

        if (intent.EnablePppoe)
        {
            new PppoeServerComposer().Compose(script, intent, dialect);
        }

        if (intent.EnableHotspot)
        {
            new HotspotComposer().Compose(script, intent);
        }

        if (intent.EnableWifi)
        {
            foreach (WifiSsidIntent wifi in intent.WifiNetworks)
            {
                dialect.AddWirelessNetwork(script, wifi, intent.WifiPackage);
            }
        }

        foundation.ComposeRadius(script, intent);
        foundation.ComposeNatAndFirewall(
            script,
            intent,
            intent.EnablePppoe ? intent.Pppoe.SubscriberCidr : null,
            intent.EnableHotspot ? RouterOsText.NetworkCidr(intent.Hotspot.GatewayCidr) : null);
        foundation.ComposeHardening(script, intent);
    }
}
