namespace RadaTik.Services.Payments;

/// <summary>قواعد اعتماد مبلغ شام كاش المستلم فعلياً مقابل المطلوب.</summary>
public static class SmartPayAmountRules
{
    /// <summary>تسامح العرض فقط (± ل.س) — لا يمنع الاعتماد.</summary>
    public const decimal MatchToleranceSyp = 100m;

    /// <summary>سقف المضاعف بدون ملاحظة إجبارية.</summary>
    public const decimal MaxMultipleWithoutNote = 3m;

    public static decimal Normalize(decimal amount) =>
        Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static bool IsWithinTolerance(decimal expected, decimal confirmed) =>
        Math.Abs(Normalize(expected) - Normalize(confirmed)) <= MatchToleranceSyp;

    public static string? Validate(decimal expected, decimal? confirmedAmount, string? adminNotes)
    {
        if (!confirmedAmount.HasValue)
        {
            return "أدخل المبلغ المستلم فعلياً من إيصال شام كاش.";
        }

        decimal confirmed = Normalize(confirmedAmount.Value);
        if (confirmed <= 0m)
        {
            return "المبلغ المستلم يجب أن يكون أكبر من صفر.";
        }

        decimal expectedNorm = Normalize(expected);
        if (expectedNorm > 0m
            && confirmed > expectedNorm * MaxMultipleWithoutNote
            && string.IsNullOrWhiteSpace(adminNotes))
        {
            return $"المبلغ المستلم يتجاوز {MaxMultipleWithoutNote:0}× المطلوب. أضف ملاحظة توضيحية قبل الاعتماد.";
        }

        return null;
    }

    public static string? BuildDifferenceNote(decimal expected, decimal confirmed)
    {
        decimal expectedNorm = Normalize(expected);
        decimal confirmedNorm = Normalize(confirmed);
        if (IsWithinTolerance(expectedNorm, confirmedNorm))
        {
            return null;
        }

        return $"متوقع {expectedNorm:N0} / مستلم {confirmedNorm:N0}";
    }

    public static string MergeAdminNotes(string? adminNotes, string? differenceNote)
    {
        string? manual = string.IsNullOrWhiteSpace(adminNotes) ? null : adminNotes.Trim();
        if (string.IsNullOrWhiteSpace(differenceNote))
        {
            return manual ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(manual))
        {
            return differenceNote;
        }

        if (manual.Contains(differenceNote, StringComparison.Ordinal))
        {
            return manual;
        }

        return $"{manual} | {differenceNote}";
    }
}
