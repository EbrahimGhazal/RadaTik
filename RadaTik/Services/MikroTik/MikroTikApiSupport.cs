using System.Globalization;
using System.Text.RegularExpressions;
using tik4net;

namespace RadaTik.Services.MikroTik;

/// <summary>دوال مساعدة مشتركة لقراءة استجابات MikroTik API.</summary>
public static class MikroTikApiSupport
{
    public static string GetSafeValue(ITikReSentence row, string key)
    {
        if (row?.Words is null || string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        if (row.Words.ContainsKey(key))
        {
            string? direct = row.Words[key];
            if (!string.IsNullOrEmpty(direct))
            {
                return direct;
            }
        }

        foreach (KeyValuePair<string, string> pair in row.Words)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)
                || string.Equals(pair.Key.TrimStart('.'), key.TrimStart('.'), StringComparison.OrdinalIgnoreCase))
            {
                return pair.Value ?? string.Empty;
            }
        }

        return string.Empty;
    }

    public static string GenerateDefaultPassword() => Guid.NewGuid().ToString()[..8];

    /// <summary>
    /// RouterOS returns <c>!empty</c> when a filtered print matches nothing.
    /// tik4net throws instead of returning an empty list.
    /// </summary>
    public static bool IsEmptyResponse(Exception? ex)
    {
        Exception? current = ex;
        while (current != null)
        {
            if (IsEmptyResponse(current.Message))
            {
                return true;
            }

            current = current.InnerException;
        }

        return false;
    }

    public static bool IsEmptyResponse(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        return message.Contains("!empty", StringComparison.OrdinalIgnoreCase)
               || message.Contains("no such item", StringComparison.OrdinalIgnoreCase);
    }

    public static bool NamesMatch(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        string a = left.Trim();
        string b = right.Trim();
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(CompactName(a), CompactName(b), StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<ITikReSentence> PrintList(
        ITikConnection connection,
        string printPath,
        string? propList = null)
    {
        if (connection is null || string.IsNullOrWhiteSpace(printPath))
        {
            return [];
        }

        ITikCommand cmd = connection.CreateCommand(printPath);
        if (!string.IsNullOrWhiteSpace(propList))
        {
            cmd.AddParameter(".proplist", propList);
        }

        try
        {
            return cmd.ExecuteList().ToList();
        }
        catch (Exception ex) when (IsEmptyResponse(ex))
        {
            return [];
        }
    }

    public static ITikReSentence? FindInPrint(IEnumerable<ITikReSentence> rows, string name)
    {
        IReadOnlyList<(string Name, string? RateLimit, ITikReSentence Row)> profiles = rows
            .Select(row => (GetSafeValue(row, "name"), (string?)GetSafeValue(row, "rate-limit"), row))
            .ToList();

        int? index = FindBestProfileIndex(
            profiles.Select(p => (p.Name, p.RateLimit)),
            name);
        return index is null ? null : profiles[index.Value].Row;
    }

    /// <summary>
    /// اختيار أفضل بروفايل: الاسم أولاً، ثم مرادف السرعة من الاسم، ثم rate-limit فقط
    /// للأسماء بلا سرعة صريحة وبشرط أن تكون المطابقة وحيدة.
    /// </summary>
    public static int? FindBestProfileIndex(
        IEnumerable<(string Name, string? RateLimit)> profiles,
        string wantedName)
    {
        if (string.IsNullOrWhiteSpace(wantedName))
        {
            return null;
        }

        List<(string Name, string? RateLimit)> list = profiles.ToList();
        if (list.Count == 0)
        {
            return null;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (NamesMatch(wantedName, list[i].Name))
            {
                return i;
            }
        }

        decimal? wantedMbps = ParseSpeedMbps(wantedName);
        if (wantedMbps is null)
        {
            return null;
        }

        List<int> byNameSpeed = [];
        for (int i = 0; i < list.Count; i++)
        {
            decimal? fromName = ParseSpeedMbps(list[i].Name);
            if (fromName is not null && SpeedsEqual(wantedMbps.Value, fromName.Value))
            {
                byNameSpeed.Add(i);
            }
        }

        if (byNameSpeed.Count == 1)
        {
            return byNameSpeed[0];
        }

        if (byNameSpeed.Count > 1)
        {
            // عدة أسماء بنفس السرعة — لا نخمن عبر rate-limit؛ نأخذ أول مرادف واضح من الاسم فقط.
            return byNameSpeed[0];
        }

        // rate-limit فقط عندما الاسم لا يصرّح بسرعة مختلفة (لتفادي 4Mbps بحد 2M/4M عند طلب 2Mbps)
        List<int> byRate = [];
        for (int i = 0; i < list.Count; i++)
        {
            decimal? namedSpeed = ParseSpeedMbps(list[i].Name);
            if (namedSpeed is not null && !SpeedsEqual(wantedMbps.Value, namedSpeed.Value))
            {
                continue;
            }

            decimal? fromRate = ParseSpeedMbps(list[i].RateLimit);
            if (fromRate is not null && SpeedsEqual(wantedMbps.Value, fromRate.Value))
            {
                byRate.Add(i);
            }
        }

        return byRate.Count == 1 ? byRate[0] : null;
    }

    public static bool ProfileIdentityMatch(string wantedName, string actualName, string? rateLimit = null)
    {
        int? index = FindBestProfileIndex([(actualName, rateLimit)], wantedName);
        return index is not null;
    }

    public static decimal? ParseSpeedMbps(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        Match match = Regex.Match(
            text,
            @"(\d+(?:\.\d+)?)\s*(gbps|mbps|kbps|[gmk])\b",
            RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            return null;
        }

        if (!decimal.TryParse(match.Groups[1].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value))
        {
            return null;
        }

        string unit = match.Groups[2].Value.ToLowerInvariant();
        return unit switch
        {
            "g" or "gbps" => value * 1000m,
            "k" or "kbps" => value / 1000m,
            _ => value
        };
    }

    public static IReadOnlyList<ITikReSentence> PrintPppProfiles(ITikConnection connection) =>
        PrintList(connection, "/ppp/profile/print");

    /// <summary>
    /// بروفايلات PPP قليلة؛ نقرأ القائمة كاملة ونطابق بالاسم أو السرعة.
    /// </summary>
    public static ITikReSentence? FindProfileByName(ITikConnection connection, string name) =>
        FindInPrint(PrintPppProfiles(connection), name);

    public static string? ActualName(ITikReSentence? row)
    {
        if (row is null)
        {
            return null;
        }

        string value = GetSafeValue(row, "name").Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static bool SpeedsEqual(decimal left, decimal right) => Math.Abs(left - right) < 0.05m;

    private static string CompactName(string value) =>
        string.Concat(value.Where(c => !char.IsWhiteSpace(c)));

    /// <summary>
    /// جلب سجل واحد بالاسم دون تنزيل القائمة كاملة من الجهاز.
    /// عدم وجود السجل يُرجع null ولا يُعتبر خطأ.
    /// </summary>
    public static ITikReSentence? FindByName(ITikConnection connection, string printPath, string name)
    {
        if (connection is null || string.IsNullOrWhiteSpace(printPath) || string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        string wanted = name.Trim();
        ITikCommand cmd = connection.CreateCommand(printPath);
        cmd.AddParameter("?name", wanted);
        try
        {
            // أسماء PPP على MikroTik حسّاسة لحالة الأحرف. مطابقة البروفايل هنا كانت تتجاهل ذلك.
            foreach (ITikReSentence row in cmd.ExecuteList())
            {
                if (SecretNamesEqual(GetSafeValue(row, "name"), wanted))
                {
                    return row;
                }
            }
        }
        catch (Exception ex) when (IsEmptyResponse(ex))
        {
            // RouterOS returns !empty when the filtered print matches nothing.
        }

        return null;
    }

    public static bool SecretNamesEqual(string? left, string? right) =>
        !string.IsNullOrWhiteSpace(left)
        && !string.IsNullOrWhiteSpace(right)
        && string.Equals(left.Trim(), right.Trim(), StringComparison.Ordinal);

    /// <summary>
    /// يجد حساب PPP واحداً إذا اختلفت حالة الأحرف فقط. أكثر من تطابق يعني أسماء مختلفة يجب عدم تخمينها.
    /// </summary>
    public static ITikReSentence? FindUniqueSecretIgnoreCase(
        IEnumerable<ITikReSentence> rows,
        string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        string wanted = name.Trim();
        ITikReSentence? found = null;
        foreach (ITikReSentence row in rows)
        {
            string actual = GetSafeValue(row, "name").Trim();
            if (!string.Equals(actual, wanted, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (found is not null)
            {
                return null;
            }

            found = row;
        }

        return found;
    }

    public static bool IsAlreadyExistsMessage(Exception ex)
    {
        string text = ex.Message + " " + (ex.InnerException?.Message ?? string.Empty);
        return text.Contains("موجود مسبقاً", StringComparison.OrdinalIgnoreCase)
               || text.Contains("already exists", StringComparison.OrdinalIgnoreCase)
               || text.Contains("already have such", StringComparison.OrdinalIgnoreCase)
               || text.Contains("failure: already", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// tik4net يرمي هذا عندما يصل رد أمر سابق (مثل print) إلى ExecuteNonQuery التالي.
    /// </summary>
    public static bool IsUnexpectedResponse(Exception? ex)
    {
        Exception? current = ex;
        while (current != null)
        {
            string text = current.Message ?? string.Empty;
            if (text.Contains("Single response sentence expected", StringComparison.OrdinalIgnoreCase)
                || text.Contains("TikCommandUnexpectedResponse", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            current = current.InnerException;
        }

        return false;
    }
}
