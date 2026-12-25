using RadaTik.Services.MikroTik;

namespace RadaTik.Services.Traffic;

/// <summary>Safe, non-leaky error text for SignalR / UI clients.</summary>
public static class TrafficClientErrorMessages
{
    public const string ConnectFailed = "تعذر الاتصال بالراوتر أو انتهت مهلة الاستجابة.";
    public const string ReadFailed = "تعذر قراءة ترافيك الواجهات من MikroTik.";
    public const string CircuitOpen = "السيرفر غير متاح مؤقتاً — سيتم إعادة المحاولة تلقائياً قريباً.";

    public static string FromException(Exception ex) =>
        MikroTikConnectionSupport.IsHardConnectFailure(ex) ? ConnectFailed : ReadFailed;
}
