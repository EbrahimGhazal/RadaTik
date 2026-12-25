using RadaTik.Models;

namespace RadaTik.Services.Payments.Channels;

public sealed class PaymentChannelResolver(IEnumerable<IPaymentChannel> channels) : IPaymentChannelResolver
{
    private readonly IReadOnlyList<IPaymentChannel> _channels = channels.ToList();

    public IReadOnlyList<IPaymentChannel> All => _channels;

    public IPaymentChannel Resolve(ClientPaymentProvider provider)
    {
        // الافتراضي اليدوي عند وجود أكثر من قناة لنفس المزوّد (ShamCash + ShamCashApi).
        IPaymentChannel? channel = _channels.FirstOrDefault(c =>
            c.Provider == provider &&
            string.Equals(c.Key, ShamCashManualPaymentChannel.ChannelKey, StringComparison.OrdinalIgnoreCase))
            ?? _channels.FirstOrDefault(c => c.Provider == provider);
        return channel
               ?? throw new InvalidOperationException($"لا توجد قناة دفع مسجّلة للمزوّد {provider}.");
    }

    public IPaymentChannel Resolve(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("مفتاح قناة الدفع فارغ.", nameof(key));
        }

        IPaymentChannel? channel = _channels.FirstOrDefault(
            c => string.Equals(c.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));
        return channel
               ?? throw new InvalidOperationException($"لا توجد قناة دفع بالمفتاح '{key}'.");
    }
}
