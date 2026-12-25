using RadaTik.ViewModels.Receipts;

namespace RadaTik.Helpers;

public static class SystemAdminReceiptsIndex
{
    public const int DefaultPageSize = 25;
    public static readonly int[] AllowedPageSizes = [10, 25, 50, 100];

    public static int NormalizePage(int page) => page < 1 ? 1 : page;

    public static int NormalizePageSize(int pageSize) =>
        AllowedPageSizes.Contains(pageSize) ? pageSize : DefaultPageSize;

    public static string? NormalizeSource(string? source)
    {
        if (string.Equals(source, "company", StringComparison.OrdinalIgnoreCase))
        {
            return "company";
        }

        if (string.Equals(source, "collection", StringComparison.OrdinalIgnoreCase))
        {
            return "collection";
        }

        return null;
    }

    public static string? NormalizeText(string? value)
    {
        string trimmed = (value ?? string.Empty).Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    public static bool MatchesQuery(ReceiptRowViewModel row, string? query)
    {
        string? q = NormalizeText(query);
        if (q is null)
        {
            return true;
        }

        return Contains(row.PartyName, q)
            || Contains(row.PaymentMethod, q)
            || Contains(row.ReferenceNumber, q)
            || Contains(row.ApprovedBy, q)
            || Contains(row.Notes, q)
            || row.SourceId.ToString().Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    public static bool MatchesSource(ReceiptRowViewModel row, string? source)
    {
        string? normalized = NormalizeSource(source);
        if (normalized is null)
        {
            return true;
        }

        return normalized == "company"
            ? row.SourceType == ReceiptSourceType.CompanyTopUp
            : row.SourceType == ReceiptSourceType.CollectionPointTopUp;
    }

    public static bool MatchesMethod(ReceiptRowViewModel row, string? method)
    {
        string? normalized = NormalizeText(method);
        if (normalized is null)
        {
            return true;
        }

        return string.Equals(row.PaymentMethod, normalized, StringComparison.OrdinalIgnoreCase);
    }

    public static SystemAdminReceiptsPageResult Build(
        IEnumerable<ReceiptRowViewModel> dateFiltered,
        string? query,
        string? source,
        string? method,
        int page,
        int pageSize)
    {
        List<ReceiptRowViewModel> searched = dateFiltered
            .Where(row => MatchesQuery(row, query))
            .OrderByDescending(row => row.ApprovedAt)
            .ThenByDescending(row => row.SourceId)
            .ToList();

        int companyCount = searched.Count(row => row.SourceType == ReceiptSourceType.CompanyTopUp);
        int collectionCount = searched.Count(row => row.SourceType == ReceiptSourceType.CollectionPointTopUp);

        List<ReceiptRowViewModel> sourced = searched
            .Where(row => MatchesSource(row, source))
            .ToList();

        List<string> methods = sourced
            .Select(row => string.IsNullOrWhiteSpace(row.PaymentMethod) ? "—" : row.PaymentMethod)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        List<ReceiptRowViewModel> filtered = sourced
            .Where(row => MatchesMethod(row, method))
            .ToList();

        int normalizedSize = NormalizePageSize(pageSize);
        int matchedCount = filtered.Count;
        int totalPages = Math.Max(1, (int)Math.Ceiling(matchedCount / (double)normalizedSize));
        int normalizedPage = Math.Min(NormalizePage(page), totalPages);

        List<ReceiptRowViewModel> pageItems = filtered
            .Skip((normalizedPage - 1) * normalizedSize)
            .Take(normalizedSize)
            .ToList();

        List<ReceiptMethodSummaryViewModel> byMethod = filtered
            .GroupBy(row => string.IsNullOrWhiteSpace(row.PaymentMethod) ? "—" : row.PaymentMethod)
            .OrderByDescending(group => group.Sum(row => row.AmountSYP))
            .Select(group => new ReceiptMethodSummaryViewModel
            {
                Method = group.Key,
                Count = group.Count(),
                TotalSYP = group.Sum(row => row.AmountSYP),
                TotalUSD = group.Sum(row => row.AmountUSD)
            })
            .ToList();

        return new SystemAdminReceiptsPageResult
        {
            Query = NormalizeText(query),
            Source = NormalizeSource(source),
            MethodFilter = NormalizeText(method),
            Page = normalizedPage,
            PageSize = normalizedSize,
            TotalPages = totalPages,
            MatchedCount = matchedCount,
            CompanyCount = companyCount,
            CollectionCount = collectionCount,
            Methods = methods,
            Filtered = filtered,
            PageItems = pageItems,
            ByMethod = byMethod,
            TotalSYP = filtered.Sum(row => row.AmountSYP),
            TotalUSD = filtered.Sum(row => row.AmountUSD)
        };
    }

    public static string NormalizeReceiptUrl(string? raw)
    {
        string path = (raw ?? string.Empty).Trim().Replace('\\', '/');
        if (path.Length == 0)
        {
            return string.Empty;
        }

        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        if (path.StartsWith("~/", StringComparison.Ordinal))
        {
            path = path[1..];
        }

        if (!path.StartsWith('/'))
        {
            path = "/" + path;
        }

        return path;
    }

    private static bool Contains(string? value, string query) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Contains(query, StringComparison.OrdinalIgnoreCase);
}

public sealed class SystemAdminReceiptsPageResult
{
    public string? Query { get; init; }
    public string? Source { get; init; }
    public string? MethodFilter { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalPages { get; init; }
    public int MatchedCount { get; init; }
    public int CompanyCount { get; init; }
    public int CollectionCount { get; init; }
    public IReadOnlyList<string> Methods { get; init; } = [];
    public IReadOnlyList<ReceiptRowViewModel> Filtered { get; init; } = [];
    public IReadOnlyList<ReceiptRowViewModel> PageItems { get; init; } = [];
    public IReadOnlyList<ReceiptMethodSummaryViewModel> ByMethod { get; init; } = [];
    public decimal TotalSYP { get; init; }
    public decimal TotalUSD { get; init; }
}
