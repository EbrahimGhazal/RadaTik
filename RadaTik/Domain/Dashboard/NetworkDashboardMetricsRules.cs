using RadaTik.Domain.Common;

namespace RadaTik.Domain.Dashboard;

/// <summary>قواعد نقية لحساب نسب/مؤشرات لوحات الشبكات (بدون DbContext).</summary>
public static class NetworkDashboardMetricsRules
{
    public static ServiceResult EnsureNetworkSelected(int? networkId)
    {
        if (!networkId.HasValue || networkId.Value <= 0)
        {
            return ServiceResult.Fail("يرجى تحديد شبكة أولاً.");
        }

        return ServiceResult.Ok();
    }

    public static double ClientsChangePercent(int newThisMonth, int newLastMonth)
    {
        if (newLastMonth <= 0)
        {
            return 0d;
        }

        return Math.Round(((double)(newThisMonth - newLastMonth) / newLastMonth) * 100d, 1);
    }

    public static int InactiveCount(int total, int active)
    {
        int inactive = total - active;
        return inactive < 0 ? 0 : inactive;
    }
}
