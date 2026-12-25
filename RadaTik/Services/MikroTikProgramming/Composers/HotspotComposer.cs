using RadaTik.Domain.MikroTikProgramming;
using RadaTik.Services.MikroTikProgramming.RouterOs;

namespace RadaTik.Services.MikroTikProgramming.Composers;

/// <summary>يبني Hotspot: جسر، مجمع، DHCP، بروفايل، خادم، وشريحة سرعة.</summary>
public sealed class HotspotComposer
{
    public void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent)
    {
        HotspotIntent hotspot = intent.Hotspot;
        string bridge = RouterOsText.Name(hotspot.Interface, "bridge-hotspot");
        IEnumerable<string> ports = MikroTikPortPlanner.HotspotPorts(intent);

        script.Section("خادم Hotspot");
        script.Comment("Hotspot يعمل على واجهة الضيوف. ارفع ملفات صفحة الدخول بعد الاستيراد.");
        new IspFoundationComposer().ComposeLanBridge(script, intent, bridge, ports);

        string gatewayIp = hotspot.GatewayCidr.Split('/')[0];
        script.AddIfMissing(
            $"/ip address find address={hotspot.GatewayCidr}",
            $"/ip address add address={hotspot.GatewayCidr} interface={bridge} comment=\"RADATIK:hotspot-gw\"");
        script.AddIfMissing(
            $"/ip pool find name={hotspot.PoolName}",
            $"/ip pool add name={hotspot.PoolName} ranges={hotspot.PoolRange} comment=\"RADATIK:hotspot-pool\"");
        script.AddIfMissing(
            $"/ip dhcp-server find name=dhcp-{bridge}",
            $"/ip dhcp-server add name=dhcp-{bridge} interface={bridge} address-pool={hotspot.PoolName} lease-time=1h disabled=no comment=\"RADATIK:hotspot-dhcp\"");
        script.AddIfMissing(
            $"/ip dhcp-server network find gateway={gatewayIp}",
            $"/ip dhcp-server network add address={ToNetwork(hotspot.GatewayCidr)} gateway={gatewayIp} dns-server={gatewayIp} comment=\"RADATIK:hotspot-dhcp-net\"");

        script.AddIfMissing(
            $"/ip hotspot profile find name={hotspot.ServerName}-profile",
            $"/ip hotspot profile add name={hotspot.ServerName}-profile hotspot-address={gatewayIp} dns-name={hotspot.DnsName} html-directory=hotspot login-by=http-chap,http-pap{(hotspot.UseRadius ? " use-radius=yes" : "")} comment=\"RADATIK:hotspot-profile\"");
        script.AddIfMissing(
            $"/ip hotspot find name={hotspot.ServerName}",
            $"/ip hotspot add name={hotspot.ServerName} interface={bridge} address-pool={hotspot.PoolName} profile={hotspot.ServerName}-profile disabled=no comment=\"RADATIK:hotspot-server\"");
        script.AddIfMissing(
            $"/ip hotspot user profile find name={hotspot.UserProfile}",
            $"/ip hotspot user profile add name={hotspot.UserProfile} shared-users={Math.Max(1, hotspot.SharedUsers)} rate-limit={hotspot.RateLimit} comment=\"RADATIK:hotspot-user-profile\"");

        script.Comment("تأكد أن حزمة hotspot مفعّلة: /system package print");
        script.Comment("أنشئ مستخدمي Hotspot من داخل MikroTik: /ip hotspot user add name=guest password=CHANGE-ME profile=" + hotspot.UserProfile);
        script.Comment("ارفع login.html إلى مجلد hotspot على الراوتر ثم أعد فتح صفحة البوابة.");
        script.Comment("تحقق: /ip hotspot print  و  /ip hotspot active print");
    }

    private static string ToNetwork(string cidr)
    {
        string[] parts = cidr.Split('/');
        string[] oct = parts[0].Split('.');
        return oct.Length == 4 && parts.Length == 2 ? $"{oct[0]}.{oct[1]}.{oct[2]}.0/{parts[1]}" : cidr;
    }
}
