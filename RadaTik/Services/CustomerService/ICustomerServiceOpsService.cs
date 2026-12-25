using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public interface ICustomerServiceOpsService
{
    Task<NetworkCustomerServiceSettings> GetOrCreateSettingsAsync(int selectedNetworkId, CancellationToken ct = default);

    Task SaveSettingsAsync(int selectedNetworkId, NetworkCustomerServiceSettings input, CancellationToken ct = default);

    /// <summary>حفظ تفعيل ووقت إرسال الملخص اليومي (توقيت دمشق) فقط.</summary>
    Task SaveDailySummaryScheduleAsync(
        int selectedNetworkId,
        bool enabled,
        int hourLocal,
        int minuteLocal,
        CancellationToken ct = default);

    Task<CustomerServiceDailySummary> BuildDailySummaryAsync(int selectedNetworkId, CancellationToken ct = default);

    /// <summary>دورة خلفية: حملات انقطاع + ملخص يومي لكل الشبكات المفعّلة.</summary>
    Task RunBackgroundCycleAsync(CancellationToken ct = default);

    Task<CustomerServiceActionResult> SendOutboundAsync(
        int selectedNetworkId,
        int conversationId,
        string actorUserId,
        CustomerServiceChannel channel,
        string? bodyOverride,
        CancellationToken ct = default);

    Task<CustomerServiceActionResult> IngestTelegramUpdateAsync(
        string botTokenHint,
        long chatId,
        string text,
        CancellationToken ct = default);
}
