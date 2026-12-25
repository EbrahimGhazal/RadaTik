using RadaTik.Domain.Erp;
using RadaTik.Models;
using RadaTik.Models.Business;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class ErpWorkspaceTests
{
    [Fact]
    public void JournalSourceCatalog_CoversEverySourceAndKeepsTheType()
    {
        foreach (JournalSourceType type in Enum.GetValues<JournalSourceType>())
        {
            JournalSourceDescriptor descriptor = JournalSourceCatalog.Describe(type);
            Assert.Equal(type, descriptor.Type);
            Assert.False(string.IsNullOrWhiteSpace(descriptor.Label));
            Assert.Contains(type, JournalSourceCatalog.KnownTypes);
        }
    }

    [Fact]
    public void AmountSplit_KeepsLiraAndDollarApart()
    {
        ErpAmountSplit.Totals totals = ErpAmountSplit.Of(
        [
            (100m, PricingCurrency.SYP_New),
            (20m, PricingCurrency.SYP_Old),
            (7m, PricingCurrency.USD),
            (3m, PricingCurrency.USD)
        ]);

        Assert.Equal(120m, totals.Syp);
        Assert.Equal(10m, totals.Usd);
    }

    [Theory]
    [InlineData(JournalSourceType.MaterialPurchase, "MaterialPurchaseInvoices", true)]
    [InlineData(JournalSourceType.MaterialSalesCogs, "MaterialSalesInvoices", true)]
    [InlineData(JournalSourceType.MaintenanceRevenue, "MaintenanceInvoices", true)]
    [InlineData(JournalSourceType.PayrollPayment, "Payroll", false)]
    [InlineData(JournalSourceType.OpeningCapital, "LaunchWizard", false)]
    public void JournalSourceCatalog_PointsPostedEntriesAtTheirDocument(
        JournalSourceType type,
        string controller,
        bool passId)
    {
        JournalSourceDescriptor descriptor = JournalSourceCatalog.Describe(type);
        Assert.Equal(controller, descriptor.Controller);
        Assert.Equal(passId, descriptor.PassSourceId);
    }
}
