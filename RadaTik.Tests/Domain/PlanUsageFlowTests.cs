using RadaTik.Domain.Dashboard;
using RadaTik.Models;
using Xunit;

namespace RadaTik.Tests.Domain;

public class PlanUsageFlowTests
{
    [Fact]
    public void Build_MergesSameName_AndUsesShareOfAllSubscribers()
    {
        PlanUsageSlice[] slices =
        [
            new("10 Mbps", 1, "برج الزراعة", true, 30),
            new("10 mbps", 2, "برج المشروع", true, 10),
            new("20 Mbps", 1, "برج الزراعة", false, 10)
        ];
        PlanUsageProfile[] profiles =
        [
            new("10 Mbps", 10, SpeedUnit.Mbps, null, null, 15000m, BillingCycle.Monthly, true),
            new("10 Mbps", 10, SpeedUnit.Mbps, null, null, 15000m, BillingCycle.Monthly, true)
        ];

        PlanUsageFlow flow = PlanUsageFlowBuilder.Build(100, slices, profiles);

        PlanUsageNode ten = Assert.Single(flow.Nodes, n => n.Name == "10 Mbps");
        Assert.Equal(40, ten.Subscribers);
        Assert.Equal(40m, ten.PercentOfTotal);
        Assert.Equal(2, ten.MergedProfileCount);
        Assert.Equal(2, ten.Towers.Count);
        Assert.Equal(30, ten.Towers[0].Subscribers);
        Assert.Equal("برج الزراعة", ten.Towers[0].Name);
        Assert.Equal("10 Mbps", ten.SpeedLabel);
        Assert.Equal(10m, ten.SpeedMbps);
        Assert.Equal("15,000", ten.PriceLabel);
        // 10 Mbps × 40 + 20 Mbps × 10
        Assert.Equal(600m, flow.TotalSpeedMbps);
    }

    [Fact]
    public void Build_ExposesDownloadSpeedInMbps_ForSorting()
    {
        PlanUsageFlow flow = PlanUsageFlowBuilder.Build(
            10,
            [
                new PlanUsageSlice("4Mbps", null, null, true, 6),
                new PlanUsageSlice("باقة خاصة", null, null, true, 4)
            ],
            [
                new PlanUsageProfile("4Mbps", 4, SpeedUnit.Mbps, null, null, 1m, BillingCycle.Monthly, true),
                new PlanUsageProfile("باقة خاصة", 2500, SpeedUnit.Kbps, null, null, 1m, BillingCycle.Monthly, true)
            ]);

        Assert.Equal(4m, Assert.Single(flow.Nodes, n => n.Name == "4Mbps").SpeedMbps);
        Assert.Equal(2.5m, Assert.Single(flow.Nodes, n => n.Name == "باقة خاصة").SpeedMbps);
    }

    [Fact]
    public void Build_ReadsSpeedFromPlanName_WhenProfileMissing()
    {
        PlanUsageFlow flow = PlanUsageFlowBuilder.Build(1, [new PlanUsageSlice("20Mbps", null, null, true, 1)], []);

        Assert.Equal(20m, Assert.Single(flow.Nodes).SpeedMbps);
    }

    [Fact]
    public void Build_BlankName_BecomesUnassignedPlan()
    {
        PlanUsageFlow flow = PlanUsageFlowBuilder.Build(4, [new PlanUsageSlice("  ", null, null, true, 4)], []);

        PlanUsageNode node = Assert.Single(flow.Nodes);
        Assert.Equal(PlanUsageFlowBuilder.UnassignedPlanName, node.Name);
        Assert.Equal(PlanUsageFlowBuilder.UnassignedTowerName, Assert.Single(node.Towers).Name);
        Assert.Equal(100m, node.PercentOfTotal);
    }
}
