using RadaTik.Domain.MikroTikProgramming;
using RadaTik.Services.MikroTikProgramming.RouterOs;

namespace RadaTik.Services.MikroTikProgramming.Composers;

/// <summary>أساس مشترك: هوية، وقت، WAN، قوائم الواجهات، NAT، وجدار حالة.</summary>
public sealed class IspFoundationComposer
{
    public void ComposeHeader(RouterOsScriptBuilder script, MikroTikProgramIntent intent)
    {
        MikroTikScenarioDefinition scenario = MikroTikScenarioCatalog.Get(intent.ScenarioKey);
        script.Comment("RADATIK MikroTik Programming");
        script.Comment($"السيناريو: {scenario.Title}");
        script.Comment($"الموديل: {intent.BoardModel} | RouterOS {intent.RouterOsMajor}");
        script.Comment($"الوضع: {(intent.WorkMode == MikroTikProgramWorkMode.Additive ? "إضافة على جهاز قائم" : "بناء كامل")}");
        script.Comment("هذا الملف لا يُنفَّذ من المنصة. راجعه ثم استورده داخل MikroTik فقط.");
        script.Comment("خذ نسخة /export قبل الاستيراد. لا تلصق بناءً كاملاً على سيرفر إنتاج بلا مراجعة.");
        if (!string.IsNullOrWhiteSpace(intent.CustomNotes))
        {
            script.Comment("ملاحظات المدير: " + intent.CustomNotes.Replace('\n', ' '));
        }
    }

    public void ComposeSystem(RouterOsScriptBuilder script, MikroTikProgramIntent intent)
    {
        script.Section("الهوية والوقت وDNS");
        script.Set("/system identity", $"name={RouterOsText.Name(intent.Identity, "RadaTik-GW")}");
        script.Set("/system clock", $"time-zone-name={intent.TimeZone}");
        script.Set("/ip dns", $"servers={intent.DnsServers} allow-remote-requests=yes");
        script.Line("/system ntp client set enabled=yes");
        if (intent.RouterOsMajor >= 7)
        {
            script.AddIfMissing(
                "/system ntp client servers find address=time.google.com",
                "/system ntp client servers add address=time.google.com comment=\"RADATIK:ntp\"");
        }
        else
        {
            script.Set("/system ntp client", "primary-ntp=216.239.35.0");
        }
    }

    public void ComposeInterfaceLists(RouterOsScriptBuilder script, MikroTikProgramIntent intent)
    {
        script.Section("قوائم الواجهات");
        script.AddIfMissing("/interface list find name=WAN", "/interface list add name=WAN comment=\"RADATIK:list-wan\"");
        script.AddIfMissing("/interface list find name=LAN", "/interface list add name=LAN comment=\"RADATIK:list-lan\"");
        script.AddIfMissing("/interface list find name=MGMT", "/interface list add name=MGMT comment=\"RADATIK:list-mgmt\"");

        foreach (WanLinkIntent wan in intent.Wans)
        {
            string iface = wan.Mode == WanAddressingMode.PppoeClient
                ? RouterOsText.Name(wan.Name, "pppoe-wan")
                : wan.Interface;
            script.AddIfMissing(
                $"/interface list member find list=WAN interface={iface}",
                $"/interface list member add list=WAN interface={iface} comment=\"RADATIK:wan-member\"");
        }
    }

    public void ComposeWan(RouterOsScriptBuilder script, MikroTikProgramIntent intent)
    {
        script.Section("وصلات WAN");
        foreach (WanLinkIntent wan in intent.Wans)
        {
            switch (wan.Mode)
            {
                case WanAddressingMode.DhcpClient:
                    script.AddIfMissing(
                        $"/ip dhcp-client find interface={wan.Interface}",
                        $"/ip dhcp-client add interface={wan.Interface} add-default-route=yes use-peer-dns=no disabled=no comment=\"RADATIK:wan-dhcp\"");
                    break;
                case WanAddressingMode.Static:
                    script.AddIfMissing(
                        $"/ip address find address={wan.AddressCidr}",
                        $"/ip address add address={wan.AddressCidr} interface={wan.Interface} comment=\"RADATIK:wan-static\"");
                    script.AddIfMissing(
                        $"/ip route find dst-address=0.0.0.0/0 gateway={wan.Gateway}",
                        $"/ip route add dst-address=0.0.0.0/0 gateway={wan.Gateway} comment=\"RADATIK:wan-default\"");
                    break;
                case WanAddressingMode.PppoeClient:
                    string name = RouterOsText.Name(wan.Name, "pppoe-wan");
                    script.AddIfMissing(
                        $"/interface pppoe-client find name={name}",
                        $"/interface pppoe-client add name={name} interface={wan.Interface} user={RouterOsText.Quote(wan.PppoeUser ?? "CHANGE-ME")} password={RouterOsText.Quote(RouterOsText.PlaceholderSecret(wan.PppoePassword))} add-default-route=yes use-peer-dns=no disabled=no comment=\"RADATIK:wan-pppoe\"");
                    break;
            }
        }
    }

    public void ComposeLanBridge(RouterOsScriptBuilder script, MikroTikProgramIntent intent, string bridgeName, IEnumerable<string> ports)
    {
        string bridge = RouterOsText.Name(bridgeName, "bridge-lan");
        script.Section("جسر " + bridge);
        script.AddIfMissing(
            $"/interface bridge find name={bridge}",
            $"/interface bridge add name={bridge} comment=\"RADATIK:bridge\"");

        foreach (string port in ports.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            script.AddIfMissing(
                $"/interface bridge port find interface={port}",
                $"/interface bridge port add bridge={bridge} interface={port} comment=\"RADATIK:bridge-port\"");
        }

        script.AddIfMissing(
            $"/interface list member find list=LAN interface={bridge}",
            $"/interface list member add list=LAN interface={bridge} comment=\"RADATIK:lan-member\"");
        script.AddIfMissing(
            $"/interface list member find list=MGMT interface={bridge}",
            $"/interface list member add list=MGMT interface={bridge} comment=\"RADATIK:mgmt-member\"");
    }

    public void ComposeLanAddressing(RouterOsScriptBuilder script, string bridge, string cidr, string poolName, string poolRange)
    {
        script.Section("عنونة LAN وDHCP");
        script.AddIfMissing(
            $"/ip address find address={cidr}",
            $"/ip address add address={cidr} interface={bridge} comment=\"RADATIK:lan-address\"");
        script.AddIfMissing(
            $"/ip pool find name={poolName}",
            $"/ip pool add name={poolName} ranges={poolRange} comment=\"RADATIK:lan-pool\"");
        script.AddIfMissing(
            $"/ip dhcp-server find name=dhcp-{bridge}",
            $"/ip dhcp-server add name=dhcp-{bridge} interface={bridge} address-pool={poolName} disabled=no comment=\"RADATIK:lan-dhcp\"");
        string network = cidr.Contains('/') ? cidr.Split('/')[0] : cidr;
        string gateway = network;
        script.AddIfMissing(
            $"/ip dhcp-server network find address={ToNetworkCidr(cidr)}",
            $"/ip dhcp-server network add address={ToNetworkCidr(cidr)} gateway={gateway} dns-server={gateway} comment=\"RADATIK:lan-dhcp-net\"");
    }

    public void ComposeNatAndFirewall(RouterOsScriptBuilder script, MikroTikProgramIntent intent, params string?[] subscriberCidrs)
    {
        script.Section("NAT");
        script.AddIfMissing(
            "/ip firewall nat find comment=\"RADATIK:nat-wan\"",
            "/ip firewall nat add chain=srcnat out-interface-list=WAN action=masquerade comment=\"RADATIK:nat-wan\"");

        script.Section("جدار الحماية");
        script.AddIfMissing("/ip firewall filter find comment=\"RADATIK:input-est\"",
            "/ip firewall filter add chain=input connection-state=established,related action=accept comment=\"RADATIK:input-est\"");
        script.AddIfMissing("/ip firewall filter find comment=\"RADATIK:input-invalid\"",
            "/ip firewall filter add chain=input connection-state=invalid action=drop comment=\"RADATIK:input-invalid\"");
        script.AddIfMissing("/ip firewall filter find comment=\"RADATIK:input-mgmt\"",
            "/ip firewall filter add chain=input in-interface-list=MGMT action=accept comment=\"RADATIK:input-mgmt\"");
        script.AddIfMissing("/ip firewall filter find comment=\"RADATIK:input-icmp\"",
            "/ip firewall filter add chain=input protocol=icmp action=accept comment=\"RADATIK:input-icmp\"");
        script.AddIfMissing("/ip firewall filter find comment=\"RADATIK:input-wan-drop\"",
            "/ip firewall filter add chain=input in-interface-list=WAN action=drop comment=\"RADATIK:input-wan-drop\"");
        script.AddIfMissing("/ip firewall filter find comment=\"RADATIK:fwd-est\"",
            "/ip firewall filter add chain=forward connection-state=established,related action=accept comment=\"RADATIK:fwd-est\"");
        script.AddIfMissing("/ip firewall filter find comment=\"RADATIK:fwd-invalid\"",
            "/ip firewall filter add chain=forward connection-state=invalid action=drop comment=\"RADATIK:fwd-invalid\"");
        script.AddIfMissing("/ip firewall filter find comment=\"RADATIK:fwd-lan-wan\"",
            "/ip firewall filter add chain=forward in-interface-list=LAN out-interface-list=WAN action=accept comment=\"RADATIK:fwd-lan-wan\"");

        int subscriberIndex = 0;
        foreach (string? cidr in subscriberCidrs.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            subscriberIndex++;
            string tag = subscriberIndex == 1 ? "RADATIK:fwd-subscribers" : $"RADATIK:fwd-subscribers-{subscriberIndex}";
            script.AddIfMissing(
                $"/ip firewall filter find comment=\"{tag}\"",
                $"/ip firewall filter add chain=forward src-address={cidr} out-interface-list=WAN action=accept comment=\"{tag}\"");
        }

        script.AddIfMissing("/ip firewall filter find comment=\"RADATIK:fwd-drop\"",
            "/ip firewall filter add chain=forward action=drop comment=\"RADATIK:fwd-drop\"");
    }

    public void ComposeHardening(RouterOsScriptBuilder script, MikroTikProgramIntent intent)
    {
        if (!intent.EnableHardening)
        {
            return;
        }

        script.Section("تقوية الإدارة");
        script.Set("/ip service", "telnet disabled=yes");
        script.Set("/ip service", "ftp disabled=yes");
        script.Set("/ip service", "www disabled=yes");
        script.Set("/ip service", "api disabled=yes");
        string management = MikroTikPortPlanner.ManagementAddresses(intent);
        script.Line($"/ip service set ssh address={management}");
        script.Line($"/ip service set winbox address={management}");
        script.Line($"/ip service set www-ssl address={management} disabled=yes");
        script.Set("/tool mac-server", "allowed-interface-list=MGMT");
        script.Set("/tool mac-server mac-winbox", "allowed-interface-list=MGMT");
        script.Set("/ip neighbor discovery-settings", "discover-interface-list=MGMT");
        script.Comment("حساب API يبقى معطلاً هنا. فعّله لاحقاً من داخل MikroTik فقط إن احتجت مزامنة RadaTik، وقيّده بعنوان الإدارة.");
    }

    public void ComposeRadius(RouterOsScriptBuilder script, MikroTikProgramIntent intent)
    {
        if (!(intent.EnableRadius || intent.Pppoe.UseRadius || intent.Hotspot.UseRadius))
        {
            return;
        }

        script.Section("RADIUS");
        RadiusIntent radius = intent.Radius;
        script.AddIfMissing(
            $"/radius find address={radius.Address}",
            $"/radius add address={radius.Address} secret={RouterOsText.Quote(RouterOsText.PlaceholderSecret(radius.Secret))} service={radius.Service} authentication-port={radius.AuthPort} accounting-port={radius.AccountingPort} comment=\"RADATIK:radius\"");
        if (intent.Pppoe.UseRadius)
        {
            script.Set("/ppp aaa", "use-radius=yes accounting=yes");
        }
    }

    private static string ToNetworkCidr(string cidr)
    {
        if (!cidr.Contains('/'))
        {
            return cidr;
        }

        string[] parts = cidr.Split('/');
        string[] oct = parts[0].Split('.');
        if (oct.Length != 4)
        {
            return cidr;
        }

        return $"{oct[0]}.{oct[1]}.{oct[2]}.0/{parts[1]}";
    }
}
