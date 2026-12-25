using RadaTik.Domain.MikroTikProgramming;
using RadaTik.Services.MikroTikProgramming;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class MikroTikProgrammingGeneratorTests
{
    private readonly RouterOsScriptGenerator _generator = new();

    [Fact]
    public void PppoeServer_EmitsServerProfilesAndKeepsWanOffSubscriberBridge()
    {
        MikroTikProgramIntent intent = ValidPppoe();
        MikroTikProgramGenerationResult result = _generator.Generate(intent);

        Assert.True(result.Success, string.Join(" ", result.Errors));
        Assert.Contains("/interface pppoe-server server add", result.ScriptBody);
        Assert.Contains("service-name=radatik-pppoe", result.ScriptBody);
        Assert.Contains("/ppp profile add name=plan-8m", result.ScriptBody);
        Assert.Contains("rate-limit=8M/2M", result.ScriptBody);
        Assert.Contains("interface=bridge-subscribers", result.ScriptBody);
        Assert.DoesNotContain("pppoe-server server add service-name=radatik-pppoe interface=ether1", result.ScriptBody);
        Assert.Contains("out-interface-list=WAN", result.ScriptBody);
        Assert.Contains("RADATIK:", result.ScriptBody);
        Assert.Contains("max-mtu=1480", result.ScriptBody);
        Assert.Contains("clamp-to-pmtu", result.ScriptBody);
        Assert.Contains("داخل MikroTik", result.Instructions);
        Assert.DoesNotContain("reset-configuration", result.ScriptBody);
        Assert.DoesNotContain("action=fasttrack", result.ScriptBody);
        Assert.Contains("winbox address=10.10.10.0/24", result.ScriptBody);
    }

    [Fact]
    public void Hotspot_EmitsServerDhcpAndLoginInstructions()
    {
        MikroTikProgramIntent intent = ValidPppoe();
        intent.ScenarioKey = MikroTikScenarioKeys.Hotspot;
        intent.EnablePppoe = false;
        intent.EnableHotspot = true;
        intent.Hotspot.Interface = "bridge-hotspot";

        MikroTikProgramGenerationResult result = _generator.Generate(intent);

        Assert.True(result.Success, string.Join(" ", result.Errors));
        Assert.Contains("/ip hotspot add name=radatik-hotspot", result.ScriptBody);
        Assert.Contains("html-directory=hotspot", result.ScriptBody);
        Assert.Contains("rate-limit=5M/5M", result.ScriptBody);
        Assert.Contains("/ip hotspot print", result.Instructions);
        Assert.DoesNotContain("/ip hotspot add name=radatik-hotspot interface=ether1", result.ScriptBody);
        Assert.Contains("lease-time=1h", result.ScriptBody);
    }

    [Fact]
    public void RejectsHotspotOnWanInterface()
    {
        MikroTikProgramIntent intent = ValidPppoe();
        intent.ScenarioKey = MikroTikScenarioKeys.Hotspot;
        intent.Hotspot.Interface = "sfp-sfpplus1";

        MikroTikProgramGenerationResult result = _generator.Generate(intent);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("WAN"));
    }

    [Fact]
    public void CustomVlan_DoesNotDuplicateFoundationHeader()
    {
        MikroTikProgramIntent intent = ValidPppoe();
        intent.ScenarioKey = MikroTikScenarioKeys.Custom;
        intent.EnablePppoe = false;
        intent.EnableHotspot = false;
        intent.EnableVlans = true;
        intent.LanPorts = ["ether2", "ether3"];

        MikroTikProgramGenerationResult result = _generator.Generate(intent);

        Assert.True(result.Success, string.Join(" ", result.Errors));
        Assert.Equal(1, CountOccurrences(result.ScriptBody, "RADATIK MikroTik Programming"));
        Assert.Contains("vlan-filtering=yes", result.ScriptBody);
    }

    [Fact]
    public void IspEdge_AllowsPppoeAndHotspotSubscriberNetworks()
    {
        MikroTikProgramIntent intent = ValidPppoe();
        intent.ScenarioKey = MikroTikScenarioKeys.IspEdge;
        intent.EnableHotspot = true;
        intent.Hotspot.Interface = "bridge-hotspot";

        MikroTikProgramGenerationResult result = _generator.Generate(intent);

        Assert.True(result.Success, string.Join(" ", result.Errors));
        Assert.Contains("/interface pppoe-server server add", result.ScriptBody);
        Assert.Contains("/ip hotspot add name=radatik-hotspot", result.ScriptBody);
        Assert.Contains("src-address=10.10.10.0/24", result.ScriptBody);
        Assert.Contains("src-address=10.20.20.0/24", result.ScriptBody);
        Assert.Contains("bridge=bridge-subscribers interface=ether2", result.ScriptBody);
        Assert.Contains("bridge=bridge-hotspot interface=ether4", result.ScriptBody);
        Assert.DoesNotContain("bridge=bridge-hotspot interface=ether2", result.ScriptBody);
        Assert.Contains("winbox address=10.10.10.0/24,10.20.20.0/24", result.ScriptBody);
    }

    [Fact]
    public void ExistingDevice_UsesAdditiveGuards()
    {
        MikroTikProgramIntent intent = ValidPppoe();
        intent.TargetMode = MikroTikProgramTargetMode.Existing;
        intent.WorkMode = MikroTikProgramWorkMode.Additive;

        MikroTikProgramGenerationResult result = _generator.Generate(intent);

        Assert.True(result.Success, string.Join(" ", result.Errors));
        Assert.Contains(":if ([:len [", result.ScriptBody);
        Assert.DoesNotContain("/ip pool remove [find]", result.ScriptBody);
        Assert.DoesNotContain("/ip address remove [find]", result.ScriptBody);
    }

    [Fact]
    public void RouterOs6And7_UseDifferentWirelessMenusForWifiRouter()
    {
        MikroTikProgramIntent v6 = ValidPppoe();
        v6.ScenarioKey = MikroTikScenarioKeys.WifiRouter;
        v6.RouterOsMajor = 6;
        v6.BoardKey = "hap-ac2";
        v6.BoardModel = "hAP ac²";
        v6.WifiCount = 2;
        v6.WifiPackage = WifiPackageKind.LegacyWireless;
        v6.Wans = [new WanLinkIntent { Interface = "ether1", Mode = WanAddressingMode.DhcpClient }];
        v6.LanPorts = ["ether2", "ether3"];

        MikroTikProgramIntent v7 = ValidPppoe();
        v7.ScenarioKey = MikroTikScenarioKeys.WifiRouter;
        v7.RouterOsMajor = 7;
        v7.BoardKey = "hap-ax2";
        v7.BoardModel = "hAP ax²";
        v7.WifiCount = 2;
        v7.WifiPackage = WifiPackageKind.WifiQcom;
        v7.Wans = [new WanLinkIntent { Interface = "ether1", Mode = WanAddressingMode.DhcpClient }];
        v7.LanPorts = ["ether2", "ether3"];

        MikroTikProgramGenerationResult r6 = _generator.Generate(v6);
        MikroTikProgramGenerationResult r7 = _generator.Generate(v7);

        Assert.True(r6.Success, string.Join(" ", r6.Errors));
        Assert.True(r7.Success, string.Join(" ", r7.Errors));
        Assert.Contains("/interface wireless set", r6.ScriptBody);
        Assert.Contains("/interface wifi set", r7.ScriptBody);
    }

    [Fact]
    public void ImportedArabicProfileName_BecomesAsciiSafe()
    {
        var profile = new RadaTik.Models.Profile
        {
            Id = 7,
            Name = "باقة CSS",
            DownloadSpeed = 10,
            DownloadSpeedUnit = RadaTik.Models.SpeedUnit.Mbps,
            UploadSpeed = 2,
            UploadSpeedUnit = RadaTik.Models.SpeedUnit.Mbps
        };

        var method = typeof(MikroTikProgrammingService).GetMethod(
            "ToSpeedProfile",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);
        var mapped = (SpeedProfileIntent)method!.Invoke(null, [profile])!;
        Assert.Equal("CSS", mapped.Name);
        Assert.True(MikroTikProgramIntentValidator.IsSafeName(mapped.Name));
        Assert.Equal("10M/2M", mapped.RateLimit);
    }

    [Fact]
    public void HotspotLoginHtml_UsesCompanyIdentityAndTheme()
    {
        string html = HotspotThemeCatalog.BuildLoginHtml(HotspotThemeCatalog.Get("teal-clean"), "شبكة الاختبار");
        Assert.Contains("<title>شبكة الاختبار</title>", html);
        Assert.Contains("#0F766E", html);
        Assert.Contains("$(link-login-only)", html);
        Assert.DoesNotContain("{title}", html);
    }

    [Fact]
    public void DiConstructor_RequiresRegisteredComposers()
    {
        Assert.Throws<InvalidOperationException>(() => new RouterOsScriptGenerator([]));
        var generator = new RouterOsScriptGenerator(
        [
            new RadaTik.Services.MikroTikProgramming.Composers.PppoeScenarioComposer()
        ]);
        MikroTikProgramGenerationResult result = generator.Generate(ValidPppoe());
        Assert.True(result.Success, string.Join(" ", result.Errors));
    }

    [Fact]
    public void RejectsPppoeOnWanInterface()
    {
        MikroTikProgramIntent intent = ValidPppoe();
        intent.Pppoe.ServerInterface = "sfp-sfpplus1";

        MikroTikProgramGenerationResult result = _generator.Generate(intent);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("WAN"));
    }

    private static MikroTikProgramIntent ValidPppoe()
    {
        var service = new MikroTikProgrammingService(null!, new RouterOsScriptGenerator());
        MikroTikProgramIntent intent = service.CreateDefaultIntent(MikroTikScenarioKeys.PppoeServer);
        intent.Wans = [new WanLinkIntent { Name = "WAN1", Interface = "sfp-sfpplus1", Mode = WanAddressingMode.DhcpClient }];
        intent.LanPorts = ["ether2", "ether3", "ether4"];
        intent.Pppoe.ServerInterface = "bridge-subscribers";
        return intent;
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
