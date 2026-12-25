using RadaTik.Models.Business;
using RadaTik.Services.Payments.ShamCash;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ShamCashInvoiceLineBuilderTests
{
    [Fact]
    public void Build_GrossUp_AddsCeilPlatformFee_AndTotalEqualsNetPlusFee()
    {
        ShamCashInvoiceLines lines = ShamCashInvoiceLineBuilder.Build(
            10_000m,
            1,
            2.5m,
            OverdueRenewalPolicy.PayArrears);

        Assert.Equal(10_000m, lines.CyclePrice);
        Assert.Equal(1, lines.BillableMonths);
        Assert.Equal(10_000m, lines.RenewalNet);
        Assert.Equal(250m, lines.PlatformFee);
        Assert.Equal(10_250m, lines.Total);
        Assert.True(lines.HasPlatformFee);
        Assert.Contains(lines.Items, i => i.Kind == "RenewalNet");
        Assert.Contains(lines.Items, i => i.Kind == "PlatformFee");
        Assert.Contains(lines.Items, i => i.Kind == "Total" && i.Amount == 10_250m);
        Assert.Contains("شام كاش", lines.DisclosureArabic);
    }

    [Fact]
    public void Build_MultiMonth_MultipliesCyclePrice_ThenAppliesFeeOnNet()
    {
        ShamCashInvoiceLines lines = ShamCashInvoiceLineBuilder.Build(
            1_000m,
            3,
            2.5m,
            OverdueRenewalPolicy.PayArrears,
            ["كانون الثاني", "شباط", "آذار"]);

        Assert.Equal(3, lines.BillableMonths);
        Assert.Equal(3_000m, lines.RenewalNet);
        Assert.Equal(75m, lines.PlatformFee);
        Assert.Equal(3_075m, lines.Total);
        Assert.Contains(lines.Items, i => i.Kind == "CyclePrice" && i.Amount == 3_000m);
        Assert.Equal(3, lines.MonthNames.Count);
        Assert.Contains("المتأخرات", lines.PolicySummaryArabic);
    }

    [Fact]
    public void Build_OneMonthOnly_PolicySummary()
    {
        ShamCashInvoiceLines lines = ShamCashInvoiceLineBuilder.Build(
            500m,
            1,
            0m,
            OverdueRenewalPolicy.OneMonthOnly);

        Assert.Contains("شهر واحد فقط", lines.PolicySummaryArabic);
        Assert.False(lines.HasPlatformFee);
        Assert.Equal(500m, lines.Total);
    }

    [Fact]
    public void Build_CeilsFractionalFee()
    {
        ShamCashInvoiceLines lines = ShamCashInvoiceLineBuilder.Build(
            1001m,
            1,
            1.5m,
            OverdueRenewalPolicy.PayArrears);
        Assert.Equal(16m, lines.PlatformFee);
        Assert.Equal(1017m, lines.Total);
    }

    [Fact]
    public void ShouldSkipCollectionCommission_WhenPlatformFeeOnInvoice()
    {
        Assert.True(ShamCashInvoiceLineBuilder.ShouldSkipCollectionCommissionCharge(100m));
        Assert.False(ShamCashInvoiceLineBuilder.ShouldSkipCollectionCommissionCharge(0m));
    }

    [Fact]
    public void MerchantGate_RequiresPilotOrWrittenApproval()
    {
        ShamCashEpayOptions options = new()
        {
            PilotSingleCompanyNetworkId = 42,
            WrittenMultiCompanyApprovalOnFile = false
        };

        Assert.True(ShamCashMerchantModel.IsCompanyAllowedOnMerchantAccount(options, 42));
        Assert.False(ShamCashMerchantModel.IsCompanyAllowedOnMerchantAccount(options, 7));

        options.WrittenMultiCompanyApprovalOnFile = true;
        Assert.True(ShamCashMerchantModel.IsCompanyAllowedOnMerchantAccount(options, 7));
    }
}
