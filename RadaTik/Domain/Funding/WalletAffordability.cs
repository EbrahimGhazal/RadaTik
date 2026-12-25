using RadaTik.Domain.Common;

namespace RadaTik.Domain.Funding;

/// <summary>قاعدة أهلية الرصيد مقابل مبلغ مطلوب (منطق نقي بدون DbContext).</summary>
public static class WalletAffordability
{
    public static bool CanAfford(decimal balance, decimal requiredAmount) =>
        requiredAmount <= 0m || balance >= requiredAmount;

    public static ServiceResult EnsureCanAfford(
        decimal balance,
        decimal requiredAmount,
        string? failMessage = null)
    {
        if (CanAfford(balance, requiredAmount))
        {
            return ServiceResult.Ok();
        }

        return ServiceResult.Fail(failMessage ?? "رصيد المحفظة غير كافٍ.");
    }
}
