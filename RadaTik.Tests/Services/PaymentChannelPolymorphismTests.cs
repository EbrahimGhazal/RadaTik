using RadaTik.Models;
using RadaTik.Services.Payments.Channels;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class PaymentChannelPolymorphismTests
{
    [Fact]
    public void Resolver_Returns_ShamCash_Channel_By_Provider_And_Key()
    {
        IPaymentChannelResolver resolver = new PaymentChannelResolver([new ShamCashManualPaymentChannel()]);

        IPaymentChannel byProvider = resolver.Resolve(ClientPaymentProvider.ShamCash);
        IPaymentChannel byKey = resolver.Resolve(ShamCashManualPaymentChannel.ChannelKey);

        Assert.Same(byProvider, byKey);
        Assert.Equal(ShamCashManualPaymentChannel.ChannelKey, byProvider.Key);
        Assert.True(byProvider.Supports(PaymentIntentKind.SubscriptionRenewal));
        Assert.True(byProvider.Supports(PaymentIntentKind.SubscriberWalletTopUp));
        Assert.True(byProvider.Supports(PaymentIntentKind.ActorWalletFunding));
    }

    [Fact]
    public void ShamCash_Channel_Validates_Txn_And_Builds_Checkout()
    {
        ShamCashManualPaymentChannel channel = new();
        ClientPaymentIntent intent = new()
        {
            PublicCode = "10900000001",
            ExpectedAmount = 50000m
        };

        PaymentChannelCheckout checkout = channel.BuildCheckout(new PaymentChannelCheckoutRequest
        {
            Intent = intent,
            QrCodePath = "/qr.png"
        });
        Assert.Contains("10900000001", checkout.InstructionsHtml);
        Assert.Contains("50", checkout.InstructionsHtml);
        Assert.Contains("شام كاش", checkout.InstructionsHtml);
        Assert.Equal("/qr.png", checkout.QrCodePath);

        Assert.False(channel.ValidateProof(new PaymentChannelProofRequest { ProviderTxnId = "12" }).Ok);
        Assert.True(channel.ValidateProof(new PaymentChannelProofRequest { ProviderTxnId = "SC-1234" }).Ok);
    }

    [Fact]
    public void Resolver_Throws_When_Channel_Missing()
    {
        IPaymentChannelResolver resolver = new PaymentChannelResolver([]);
        Assert.Throws<InvalidOperationException>(() => resolver.Resolve(ClientPaymentProvider.ShamCash));
        Assert.Throws<InvalidOperationException>(() => resolver.Resolve("Bank"));
    }
}
