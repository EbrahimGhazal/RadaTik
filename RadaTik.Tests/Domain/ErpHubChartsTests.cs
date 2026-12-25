using RadaTik.Domain.Erp;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class ErpHubChartsTests
{
    [Fact]
    public void FillLastMonths_InsertsZerosForMissingMonths()
    {
        DateTime now = new(2026, 10, 13, 0, 0, 0, DateTimeKind.Utc);
        IReadOnlyList<ErpTrendMonth> months = ErpHubCharts.FillLastMonths(
            now,
            6,
            [
                (new DateTime(2026, 10, 2), 2, 100m, 50m),
                (new DateTime(2026, 8, 20), 1, 0m, 80m)
            ]);

        Assert.Equal(6, months.Count);
        Assert.Equal("2026-05", months[0].Key);
        Assert.Equal(0, months[0].Count);
        Assert.Equal("2026-08", months[3].Key);
        Assert.Equal(1, months[3].Count);
        Assert.Equal(80m, months[3].UnpaidAmount);
        Assert.Equal("2026-10", months[5].Key);
        Assert.Equal(2, months[5].Count);
        Assert.Equal(100m, months[5].PaidAmount);
        Assert.Equal(50m, months[5].UnpaidAmount);
    }
}
