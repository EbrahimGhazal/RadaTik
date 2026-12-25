using RadaTik.Domain.MikroTikProgramming;
using RadaTik.Services.MikroTikProgramming.RouterOs;

namespace RadaTik.Services.MikroTikProgramming.Composers;

/// <summary>يبني مجمّع PPPoE: جسر مشتركين، مجمع، بروفايلات، خادم، ومسار التحويل.</summary>
public sealed class PppoeServerComposer
{
    public void Compose(RouterOsScriptBuilder script, MikroTikProgramIntent intent, IRouterOsDialect dialect)
    {
        PppoeIntent pppoe = intent.Pppoe;
        string bridge = RouterOsText.Name(pppoe.ServerInterface, "bridge-subscribers");
        IEnumerable<string> ports = MikroTikPortPlanner.SubscriberPorts(intent);

        script.Section("خادم PPPoE — عزل المشتركين عن WAN");
        script.Comment("خادم PPPoE يعمل على جسر المشتركين. لا تضعه على واجهة الإنترنت.");
        new IspFoundationComposer().ComposeLanBridge(script, intent, bridge, ports);

        script.Section("مجمع عناوين PPPoE");
        script.AddIfMissing(
            $"/ip pool find name={pppoe.PoolName}",
            $"/ip pool add name={pppoe.PoolName} ranges={pppoe.PoolRange} comment=\"RADATIK:pppoe-pool\"");
        int prefix = RouterOsText.PrefixLength(pppoe.SubscriberCidr);
        script.AddIfMissing(
            $"/ip address find address={pppoe.LocalAddress}/{prefix}",
            $"/ip address add address={pppoe.LocalAddress}/{prefix} interface={bridge} comment=\"RADATIK:pppoe-local\"");

        script.Section("بروفايلات سرعة PPPoE");
        foreach (SpeedProfileIntent profile in pppoe.Profiles)
        {
            string name = RouterOsText.Name(profile.Name, "plan");
            string local = string.IsNullOrWhiteSpace(profile.LocalAddress) ? pppoe.LocalAddress : profile.LocalAddress;
            string remote = string.IsNullOrWhiteSpace(profile.RemotePool) ? pppoe.PoolName : profile.RemotePool;
            string rate = intent.SpeedMode == SpeedEnforcementMode.PppProfileRateLimit
                ? $" rate-limit={profile.RateLimit}"
                : string.Empty;
            string command =
                $"/ppp profile add name={name} local-address={local} remote-address={remote} " +
                $"dns-server={pppoe.DnsServers} only-one={(profile.OnlyOne ? "yes" : "no")}{rate} " +
                $"comment={RouterOsText.Quote("RADATIK:ppp-profile")}";
            script.AddIfMissing($"/ppp profile find name={name}", command);
        }

        if (intent.SpeedMode != SpeedEnforcementMode.PppProfileRateLimit)
        {
            ComposeQueues(script, intent, pppoe);
        }

        script.Section("تشغيل خادم PPPoE");
        dialect.AddPppoeServer(script, pppoe);
        script.AddIfMissing(
            "/ip firewall mangle find comment=\"RADATIK:pppoe-mss\"",
            "/ip firewall mangle add chain=forward protocol=tcp tcp-flags=syn action=change-mss new-mss=clamp-to-pmtu passthrough=yes comment=\"RADATIK:pppoe-mss\"");
        script.Comment("أضف حسابات المشتركين لاحقاً من داخل MikroTik أو عبر مزامنة RadaTik. هذا السكربت لا ينشئ أسراراً.");
        script.Comment("لا تفعّل قاعدة التسريع السريع على هذا الجهاز لأنها تكسر طوابير PPPoE وحدود السرعة.");
        script.Comment("تحقق بعد الاستيراد: /interface pppoe-server server print  و  /ppp profile print");
    }

    private static void ComposeQueues(RouterOsScriptBuilder script, MikroTikProgramIntent intent, PppoeIntent pppoe)
    {
        script.Section("فرض السرعة عبر الطوابير");
        if (intent.SpeedMode == SpeedEnforcementMode.PcqFairUse)
        {
            script.AddIfMissing(
                "/queue type find name=radatik-pcq-down",
                "/queue type add name=radatik-pcq-down kind=pcq pcq-classifier=dst-address comment=\"RADATIK:pcq-down\"");
            script.AddIfMissing(
                "/queue type find name=radatik-pcq-up",
                "/queue type add name=radatik-pcq-up kind=pcq pcq-classifier=src-address comment=\"RADATIK:pcq-up\"");
            script.AddIfMissing(
                "/queue tree find name=radatik-download",
                $"/queue tree add name=radatik-download parent=global queue=radatik-pcq-down packet-mark=no-mark comment=\"RADATIK:queue-down\"");
            return;
        }

        foreach (SpeedProfileIntent profile in pppoe.Profiles)
        {
            string name = "sq-" + RouterOsText.Name(profile.Name, "plan");
            script.AddIfMissing(
                $"/queue simple find name={name}",
                $"/queue simple add name={name} target={pppoe.SubscriberCidr} max-limit={profile.RateLimit} comment=\"RADATIK:simple-queue\"");
        }
    }
}
