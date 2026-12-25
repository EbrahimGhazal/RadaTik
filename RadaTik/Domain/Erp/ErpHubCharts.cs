using System.Globalization;

namespace RadaTik.Domain.Erp;

public sealed record ErpTrendMonth(string Label, string Key, int Count, decimal PaidAmount, decimal UnpaidAmount);

/// <summary>يملأ أشهر الاتجاه بأصفار حتى يظهر المخطط حتى لو لم تقع حركة في شهر ما.</summary>
public static class ErpHubCharts
{
    public const int DefaultMonths = 6;

    public static IReadOnlyList<ErpTrendMonth> FillLastMonths(
        DateTime utcNow,
        int monthCount,
        IEnumerable<(DateTime At, int Count, decimal PaidAmount, decimal UnpaidAmount)> points)
    {
        if (monthCount < 1)
        {
            monthCount = 1;
        }

        Dictionary<(int Year, int Month), (int Count, decimal Paid, decimal Unpaid)> map = points
            .GroupBy(p => (p.At.Year, p.At.Month))
            .ToDictionary(
                g => g.Key,
                g => (
                    Count: g.Sum(x => x.Count),
                    Paid: g.Sum(x => x.PaidAmount),
                    Unpaid: g.Sum(x => x.UnpaidAmount)));

        CultureInfo culture = CultureInfo.GetCultureInfo("ar-SY");
        DateTime cursor = new DateTime(utcNow.Year, utcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc)
            .AddMonths(-(monthCount - 1));

        var result = new List<ErpTrendMonth>(monthCount);
        for (int i = 0; i < monthCount; i++)
        {
            map.TryGetValue((cursor.Year, cursor.Month), out (int Count, decimal Paid, decimal Unpaid) value);
            result.Add(new ErpTrendMonth(
                cursor.ToString("MMM yyyy", culture),
                cursor.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                value.Count,
                value.Paid,
                value.Unpaid));
            cursor = cursor.AddMonths(1);
        }

        return result;
    }
}
