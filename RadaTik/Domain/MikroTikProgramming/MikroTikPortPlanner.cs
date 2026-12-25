namespace RadaTik.Domain.MikroTikProgramming;

/// <summary>يقسّم منافذ المشتركين حتى لا يدخل المنفذ نفسه في جسري PPPoE وHotspot.</summary>
public static class MikroTikPortPlanner
{
    public static IReadOnlyList<string> SubscriberPorts(MikroTikProgramIntent intent)
    {
        IReadOnlyList<string> lan = LanPorts(intent);
        if (!UsesSplit(intent) || lan.Count < 3)
        {
            return lan;
        }

        int hotspotCount = Math.Min(2, Math.Max(1, lan.Count / 3));
        return lan.Take(lan.Count - hotspotCount).ToArray();
    }

    public static IReadOnlyList<string> HotspotPorts(MikroTikProgramIntent intent)
    {
        IReadOnlyList<string> lan = LanPorts(intent);
        if (!UsesSplit(intent))
        {
            return lan;
        }

        if (lan.Count < 3)
        {
            return lan.TakeLast(1).DefaultIfEmpty("ether5").ToArray();
        }

        int hotspotCount = Math.Min(2, Math.Max(1, lan.Count / 3));
        return lan.TakeLast(hotspotCount).ToArray();
    }

    public static string ManagementAddresses(MikroTikProgramIntent intent)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(intent.ManagementCidr))
        {
            parts.Add(intent.ManagementCidr.Trim());
        }

        bool usesPppoe = intent.ScenarioKey is MikroTikScenarioKeys.PppoeServer or MikroTikScenarioKeys.IspEdge
            || (intent.ScenarioKey == MikroTikScenarioKeys.Custom && intent.EnablePppoe);
        bool usesHotspot = intent.ScenarioKey is MikroTikScenarioKeys.Hotspot or MikroTikScenarioKeys.IspEdge
            || (intent.ScenarioKey == MikroTikScenarioKeys.Custom && intent.EnableHotspot);

        if (usesPppoe && !string.IsNullOrWhiteSpace(intent.Pppoe.SubscriberCidr))
        {
            parts.Add(intent.Pppoe.SubscriberCidr.Trim());
        }

        if (usesHotspot && !string.IsNullOrWhiteSpace(intent.Hotspot.GatewayCidr))
        {
            parts.Add(ToNetwork(intent.Hotspot.GatewayCidr));
        }

        if (parts.Count == 0)
        {
            parts.Add("192.168.88.0/24");
        }

        return string.Join(",", parts.Distinct(StringComparer.OrdinalIgnoreCase));
    }

    private static bool UsesSplit(MikroTikProgramIntent intent) =>
        intent.ScenarioKey == MikroTikScenarioKeys.IspEdge
        || (intent.ScenarioKey == MikroTikScenarioKeys.Custom && intent.EnablePppoe && intent.EnableHotspot);

    private static IReadOnlyList<string> LanPorts(MikroTikProgramIntent intent)
    {
        if (intent.LanPorts.Count > 0)
        {
            return intent.LanPorts;
        }

        MikroTikInterfaceInventory inventory = MikroTikBoardCatalog.BuildInventory(
            intent.BoardKey, intent.EtherCount, intent.SfpCount, intent.SfpPlusCount,
            intent.WifiCount, intent.WifiPackage, intent.RouterOsMajor);
        HashSet<string> wan = intent.Wans.Select(w => w.Interface).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return inventory.Ethernet.Where(p => !wan.Contains(p)).ToArray();
    }

    private static string ToNetwork(string cidr)
    {
        string[] parts = cidr.Split('/');
        string[] oct = parts[0].Split('.');
        return oct.Length == 4 && parts.Length == 2 ? $"{oct[0]}.{oct[1]}.{oct[2]}.0/{parts[1]}" : cidr;
    }
}
