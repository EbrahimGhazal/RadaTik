namespace RadaTik.Services.Clients;

public interface IClientExpirationQueryService
{
    Task<ClientExpiredAccountsPageModel> BuildExpiredAccountsPageAsync(int networkId, CancellationToken ct = default);

    Task<ClientExpiringSoonPageModel> BuildExpiringIn3DaysPageAsync(int networkId, CancellationToken ct = default);

    /// <summary>
    /// اشتراكات تنتهي خلال 7 أيام — نفس منطق عدّاد لوحة التحكم (بدون تقييد IsActive).
    /// </summary>
    Task<ClientExpiringSoonPageModel> BuildExpiringIn7DaysPageAsync(int networkId, CancellationToken ct = default);
}
