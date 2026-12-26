using System.Net;
using System.Text.RegularExpressions;
using RadaTik.Models;

namespace RadaTik.Helpers;

public static class NotificationInbox
{
    public const string SortNewest = "newest";
    public const string SortOldest = "oldest";
    public const string SortUnread = "unread";
    public const string SortType = "type";
    public const string WhenAll = "all";
    public const string WhenToday = "today";
    public const string When7Days = "7d";
    public const string When30Days = "30d";
    public const string PrefsCookieName = "radatik.ntf.prefs";
    public const int DefaultPageSize = 25;
    public const int AllPageSize = 0;
    public const int MaxAllRecords = 500;
    public const int MaxBulkSelection = 500;
    public const int MaxQueryLength = 80;
    public static readonly int[] AllowedPageSizes = [5, 25, 50, 100];

    /// <summary>حد التحديد الجماعي في الصفحة.</summary>
    public const int PageSize = MaxBulkSelection;

    /// <summary>قيمة تصفية مجمّعة لكل إشعارات شام كاش (إثبات / اعتماد / رفض).</summary>
    public const int SmartPayGroupFilter = -22;

    public const string SmartPayGroupLabel = "دفعات شام كاش";

    public static string? NormalizeQuery(string? query)
    {
        string trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        return trimmed.Length <= MaxQueryLength ? trimmed : trimmed[..MaxQueryLength];
    }

    public static string NormalizeWhen(string? when) => when?.Trim().ToLowerInvariant() switch
    {
        WhenToday => WhenToday,
        When7Days => When7Days,
        When30Days => When30Days,
        _ => WhenAll
    };

    public static string WhenLabel(string? when) => NormalizeWhen(when) switch
    {
        WhenToday => "اليوم",
        When7Days => "آخر 7 أيام",
        When30Days => "آخر 30 يوماً",
        _ => "كل التواريخ"
    };

    public static DateTime? ResolveWhenStartUtc(string? when, DateTime utcNow)
    {
        string normalized = NormalizeWhen(when);
        if (normalized == WhenAll)
        {
            return null;
        }

        DateTime localNow = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            AppClock.Zone);
        DateTime localStart = normalized switch
        {
            WhenToday => localNow.Date,
            When7Days => localNow.Date.AddDays(-6),
            When30Days => localNow.Date.AddDays(-29),
            _ => localNow.Date
        };
        return TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(localStart, DateTimeKind.Unspecified),
            AppClock.Zone);
    }

    public static (int PageSize, string Sort) ReadPrefs(string? cookie)
    {
        int pageSize = DefaultPageSize;
        string sort = SortNewest;
        if (string.IsNullOrWhiteSpace(cookie))
        {
            return (pageSize, sort);
        }

        foreach (string part in cookie.Split('&', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] pair = part.Split('=', 2);
            if (pair.Length != 2)
            {
                continue;
            }

            if (pair[0] == "pageSize" && int.TryParse(pair[1], out int parsedSize))
            {
                pageSize = NormalizePageSize(parsedSize);
            }
            else if (pair[0] == "sort")
            {
                sort = NormalizeSort(pair[1]);
            }
        }

        return (pageSize, sort);
    }

    public static string WritePrefs(int pageSize, string? sort) =>
        $"pageSize={NormalizePageSize(pageSize)}&sort={NormalizeSort(sort)}";

    public static string NormalizeSort(string? sort) => sort?.Trim().ToLowerInvariant() switch
    {
        SortOldest => SortOldest,
        SortUnread => SortUnread,
        SortType => SortType,
        _ => SortNewest
    };

    public static bool GroupsByDay(string? sort)
    {
        string normalized = NormalizeSort(sort);
        return normalized is SortNewest or SortOldest;
    }

    public static bool GroupsByType(string? sort) => NormalizeSort(sort) == SortType;

    public static int NormalizePageSize(int? pageSize)
    {
        if (pageSize == AllPageSize)
        {
            return AllPageSize;
        }

        return pageSize is int size && AllowedPageSizes.Contains(size)
            ? size
            : DefaultPageSize;
    }

    public static bool ShowsAll(int pageSize) => NormalizePageSize(pageSize) == AllPageSize;

    public static int ResolveTake(int pageSize) =>
        ShowsAll(pageSize) ? MaxAllRecords : NormalizePageSize(pageSize);

    public static int TotalPages(int filteredCount, int pageSize)
    {
        if (filteredCount <= 0 || ShowsAll(pageSize))
        {
            return 1;
        }

        int take = ResolveTake(pageSize);
        return Math.Max(1, (int)Math.Ceiling(filteredCount / (double)take));
    }

    public static int NormalizePage(int? page, int totalPages)
    {
        int current = page is > 0 ? page.Value : 1;
        int last = Math.Max(1, totalPages);
        return Math.Min(current, last);
    }

    public static int RangeStart(int page, int pageSize, int displayedCount)
    {
        if (displayedCount <= 0)
        {
            return 0;
        }

        if (ShowsAll(pageSize))
        {
            return 1;
        }

        return ((Math.Max(1, page) - 1) * NormalizePageSize(pageSize)) + 1;
    }

    public static int RangeEnd(int page, int pageSize, int displayedCount) =>
        displayedCount <= 0 ? 0 : RangeStart(page, pageSize, displayedCount) + displayedCount - 1;

    public static bool IsSmartPayType(NotificationType type) =>
        type is NotificationType.SmartPayProofSubmitted
            or NotificationType.SmartPaySettled
            or NotificationType.SmartPayRejected;

    public static bool TryGetType(int? value, out NotificationType type)
    {
        if (value is int raw && Enum.IsDefined(typeof(NotificationType), raw))
        {
            type = (NotificationType)raw;
            return true;
        }

        type = default;
        return false;
    }

    public static bool TryGetTypeFilter(
        int? value,
        out NotificationType? singleType,
        out bool isSmartPayGroup)
    {
        singleType = null;
        isSmartPayGroup = false;

        if (value == SmartPayGroupFilter)
        {
            isSmartPayGroup = true;
            return true;
        }

        if (TryGetType(value, out NotificationType type))
        {
            // الروابط القديمة لنوع شام كاش منفرد تُوحَّد تحت خيار الدفعات.
            if (IsSmartPayType(type))
            {
                isSmartPayGroup = true;
                return true;
            }

            singleType = type;
            return true;
        }

        return false;
    }

    public static string FilterLabel(int? value)
    {
        if (value == SmartPayGroupFilter)
        {
            return SmartPayGroupLabel;
        }

        return TryGetType(value, out NotificationType type)
            ? TypeLabel(type)
            : string.Empty;
    }

    public static List<NotificationTypeChoice> CollapseTypeChoices(
        IEnumerable<NotificationTypeChoice> choices)
    {
        List<NotificationTypeChoice> source = choices.ToList();
        List<NotificationTypeChoice> smartPay = source
            .Where(c => IsSmartPayType((NotificationType)c.Value))
            .ToList();
        List<NotificationTypeChoice> others = source
            .Where(c => !IsSmartPayType((NotificationType)c.Value))
            .ToList();

        if (smartPay.Count > 0)
        {
            others.Add(new NotificationTypeChoice
            {
                Value = SmartPayGroupFilter,
                Label = SmartPayGroupLabel,
                Count = smartPay.Sum(c => c.Count),
                Unread = smartPay.Sum(c => c.Unread)
            });
        }

        return others
            .OrderByDescending(IsPriorityTypeChoice)
            .ThenByDescending(c => c.Unread)
            .ThenBy(c => c.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsPriorityTypeChoice(NotificationTypeChoice choice) =>
        choice.Value == SmartPayGroupFilter
        || choice.Value == (int)NotificationType.PasswordResetRequested;

    public static IQueryable<UserNotification> ApplySort(IQueryable<UserNotification> query, string? sort)
    {
        return NormalizeSort(sort) switch
        {
            SortOldest => query.OrderBy(n => n.CreatedAt).ThenBy(n => n.Id),
            SortUnread => query.OrderBy(n => n.IsRead).ThenByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id),
            SortType => query.OrderBy(n => n.Type).ThenByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id),
            _ => query.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
        };
    }

    public static string TypeLabel(NotificationType type) => type switch
    {
        NotificationType.SubscriptionExpiring => "متابعة خدمة",
        NotificationType.MaintenanceRequestSubmitted => "طلب صيانة",
        NotificationType.SpeedChangeRequestSubmitted => "تعديل سرعة",
        NotificationType.ClientJoinRequestSubmitted => "انضمام مشترك",
        NotificationType.EmployeeJoinRequestSubmitted => "انضمام موظف",
        NotificationType.ClientTopUpSubmitted => "تغذية رصيد",
        NotificationType.CollectionPointTopUpRequestSubmitted => "تغذية نقطة تحصيل",
        NotificationType.ClientWalletTopUpRequestSubmitted => "طلب تغذية رصيد",
        NotificationType.MaintenanceInvoiceIssued => "فاتورة صيانة",
        NotificationType.MaintenanceInvoicePaid => "سداد فاتورة",
        NotificationType.JoinRequestSubmitted => "طلب انضمام",
        NotificationType.ErpTaskAssigned => "مهمة",
        NotificationType.ErpRewardPenaltyPending => "مكافأة أو عقوبة",
        NotificationType.ErpRewardPenaltyReviewed => "اعتماد مكافأة",
        NotificationType.TrafficThresholdExceeded => "تنبيه ترافك",
        NotificationType.PasswordResetRequested => "كلمات المرور",
        NotificationType.CustomerServiceOfflineOutreach => "توعية انقطاع",
        NotificationType.CustomerServiceDailySummary => "ملخص خدمة العملاء",
        NotificationType.PriceOfferAvailable => "عرض أسعار",
        NotificationType.SmartPayProofSubmitted => "دفعات شام كاش",
        NotificationType.SmartPaySettled => "شام كاش — معتمدة",
        NotificationType.SmartPayRejected => "شام كاش — مرفوضة",
        NotificationType.CompanyWalletTopUpRequestSubmitted => "تغذية محفظة شركة",
        NotificationType.CompanyWalletTopUpRequestOverdue => "تأخير تغذية شركة",
        NotificationType.CompanyWalletTopUpRequestDecided => "نتيجة تغذية محفظة",
        _ => "إشعار عام"
    };

    public static string TypeIcon(NotificationType type) => type switch
    {
        NotificationType.SubscriptionExpiring => "fa-hourglass-half",
        NotificationType.MaintenanceRequestSubmitted => "fa-screwdriver-wrench",
        NotificationType.SpeedChangeRequestSubmitted => "fa-gauge-high",
        NotificationType.ClientJoinRequestSubmitted => "fa-user-plus",
        NotificationType.EmployeeJoinRequestSubmitted => "fa-id-badge",
        NotificationType.ClientTopUpSubmitted => "fa-wallet",
        NotificationType.CollectionPointTopUpRequestSubmitted => "fa-cash-register",
        NotificationType.ClientWalletTopUpRequestSubmitted => "fa-coins",
        NotificationType.MaintenanceInvoiceIssued => "fa-file-invoice",
        NotificationType.MaintenanceInvoicePaid => "fa-file-circle-check",
        NotificationType.JoinRequestSubmitted => "fa-user-plus",
        NotificationType.ErpTaskAssigned => "fa-list-check",
        NotificationType.ErpRewardPenaltyPending => "fa-scale-balanced",
        NotificationType.ErpRewardPenaltyReviewed => "fa-circle-check",
        NotificationType.TrafficThresholdExceeded => "fa-chart-line",
        NotificationType.PasswordResetRequested => "fa-key",
        NotificationType.CustomerServiceOfflineOutreach => "fa-user-clock",
        NotificationType.CustomerServiceDailySummary => "fa-headset",
        NotificationType.PriceOfferAvailable => "fa-tags",
        NotificationType.SmartPayProofSubmitted => "fa-qrcode",
        NotificationType.SmartPaySettled => "fa-circle-check",
        NotificationType.SmartPayRejected => "fa-ban",
        NotificationType.CompanyWalletTopUpRequestSubmitted => "fa-building-columns",
        NotificationType.CompanyWalletTopUpRequestOverdue => "fa-exclamation-triangle",
        NotificationType.CompanyWalletTopUpRequestDecided => "fa-file-invoice-dollar",
        _ => "fa-bell"
    };

    public static string TypeTone(NotificationType type) => type switch
    {
        NotificationType.SubscriptionExpiring or NotificationType.ErpTaskAssigned => "warning",
        NotificationType.MaintenanceRequestSubmitted or NotificationType.MaintenanceInvoiceIssued => "info",
        NotificationType.SpeedChangeRequestSubmitted or NotificationType.ErpRewardPenaltyReviewed => "primary",
        NotificationType.ClientTopUpSubmitted
            or NotificationType.CollectionPointTopUpRequestSubmitted
            or NotificationType.ClientWalletTopUpRequestSubmitted
            or NotificationType.MaintenanceInvoicePaid
            or NotificationType.SmartPaySettled => "success",
        NotificationType.ErpRewardPenaltyPending
            or NotificationType.TrafficThresholdExceeded
            or NotificationType.SmartPayRejected => "danger",
        NotificationType.PasswordResetRequested => "warning",
        NotificationType.CustomerServiceOfflineOutreach => "warning",
        NotificationType.CustomerServiceDailySummary => "info",
        NotificationType.PriceOfferAvailable => "warning",
        NotificationType.SmartPayProofSubmitted => "warning",
        NotificationType.CompanyWalletTopUpRequestSubmitted => "warning",
        NotificationType.CompanyWalletTopUpRequestOverdue => "danger",
        NotificationType.CompanyWalletTopUpRequestDecided => "success",
        _ => "neutral"
    };

    /// <summary>
    /// Stored timestamps use the server clock (UTC in production). Display them in Damascus time.
    /// </summary>
    public static DateTime ToDamascus(DateTime stored)
    {
        DateTime utc = stored.Kind == DateTimeKind.Local
            ? stored.ToUniversalTime()
            : DateTime.SpecifyKind(stored, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, AppClock.Zone);
    }

    public static string FormatWhen(DateTime stored, DateTime utcNow)
    {
        DateTime createdUtc = stored.Kind == DateTimeKind.Local
            ? stored.ToUniversalTime()
            : DateTime.SpecifyKind(stored, DateTimeKind.Utc);
        DateTime nowUtc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        TimeSpan delta = nowUtc - createdUtc;
        if (delta < TimeSpan.Zero)
        {
            delta = TimeSpan.Zero;
        }

        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(createdUtc, AppClock.Zone);
        DateTime localNow = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, AppClock.Zone);
        if (delta.TotalMinutes < 1)
        {
            return "الآن";
        }

        if (delta.TotalMinutes < 60)
        {
            return $"قبل {(int)delta.TotalMinutes} د";
        }

        if (local.Date == localNow.Date)
        {
            return $"اليوم {local:HH:mm}";
        }

        if (local.Date == localNow.Date.AddDays(-1))
        {
            return $"أمس {local:HH:mm}";
        }

        if (delta.TotalDays < 7)
        {
            return $"قبل {(int)delta.TotalDays} أيام";
        }

        return local.ToString("yyyy/MM/dd HH:mm");
    }

    public static string FormatExact(DateTime stored) => ToDamascus(stored).ToString("yyyy/MM/dd HH:mm");

    public static string DayGroupLabel(DateTime stored, DateTime utcNow)
    {
        DateTime local = ToDamascus(stored);
        DateTime localNow = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            AppClock.Zone);
        if (local.Date == localNow.Date)
        {
            return "اليوم";
        }

        if (local.Date == localNow.Date.AddDays(-1))
        {
            return "أمس";
        }

        return local.ToString("yyyy/MM/dd");
    }

    /// <summary>
    /// نص تنبيه تغذية رصيد مع اسم المشترك إن توفر.
    /// </summary>
    public static string BuildClientTopUpMessage(
        int clientId,
        string? clientName,
        decimal amount,
        string sourceDisplayName,
        string? actorDisplayName)
    {
        string who = string.IsNullOrWhiteSpace(clientName)
            ? $"المشترك #{clientId}"
            : $"المشترك {clientName.Trim()} #{clientId}";
        string actor = string.IsNullOrWhiteSpace(actorDisplayName)
            ? string.Empty
            : $" بواسطة {actorDisplayName.Trim()}";
        return $"تمت تغذية رصيد {who} بمبلغ {amount:N0} ل.س عبر {sourceDisplayName}{actor}.";
    }

    /// <summary>
    /// تمييز اسم المشترك ورقم # والمبلغ بألوان مختلفة للعرض الآمن كـ HTML.
    /// </summary>
    public static int? TryParseEntityId(string? key)
    {
        string[] parts = (key ?? string.Empty).Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return null;
        }

        return int.TryParse(parts[1], out int id) ? id : null;
    }

    public static string HighlightMessageHtml(string? message, string? clientName = null)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return string.Empty;
        }

        string text = message.Trim();

        // إدراج الاسم في الرسائل القديمة التي تحتوي فقط على #الرقم
        if (!string.IsNullOrWhiteSpace(clientName) &&
            !text.Contains(clientName, StringComparison.Ordinal) &&
            Regex.IsMatch(text, @"المشترك\s*#\d+"))
        {
            text = Regex.Replace(
                text,
                @"المشترك\s*(#\d+)",
                $"المشترك {clientName.Trim()} $1",
                RegexOptions.CultureInvariant);
        }

        string encoded = WebUtility.HtmlEncode(text);

        // المبلغ: 1,010 ل.س
        encoded = Regex.Replace(
            encoded,
            @"(\d{1,3}(?:,\d{3})*(?:\.\d+)?)\s*(ل\.س)",
            """<span class="ntf-hl ntf-hl--amount">$1</span> <span class="ntf-hl ntf-hl--currency">$2</span>""",
            RegexOptions.CultureInvariant);

        // رقم المشترك: #846
        encoded = Regex.Replace(
            encoded,
            @"(#\d+)",
            """<span class="ntf-hl ntf-hl--id">$1</span>""",
            RegexOptions.CultureInvariant);

        if (!string.IsNullOrWhiteSpace(clientName))
        {
            string encodedName = WebUtility.HtmlEncode(clientName.Trim());
            encoded = encoded.Replace(
                encodedName,
                $"""<span class="ntf-hl ntf-hl--name">{encodedName}</span>""",
                StringComparison.Ordinal);
        }

        return encoded;
    }
}

public sealed class NotificationInboxPage
{
    public required IReadOnlyList<NotificationInboxItem> Items { get; init; }

    public bool UnreadOnly { get; init; }

    public string Sort { get; init; } = NotificationInbox.SortNewest;

    public string? Query { get; init; }

    public string When { get; init; } = NotificationInbox.WhenAll;

    public int? Type { get; init; }

    public string? TypeLabel { get; init; }

    public int UnreadCount { get; init; }

    public int TotalCount { get; init; }

    public int FilteredCount { get; init; }

    public bool Truncated { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = NotificationInbox.DefaultPageSize;

    public int TotalPages { get; init; } = 1;

    public int RangeStart { get; init; }

    public int RangeEnd { get; init; }

    public bool ShowAll => NotificationInbox.ShowsAll(PageSize);

    public required IReadOnlyList<NotificationTypeChoice> Types { get; init; }
}

public sealed class NotificationInboxItem
{
    public int Id { get; init; }

    public string Title { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    /// <summary>نص الرسالة مع تمييز HTML آمن (اسم / رقم / مبلغ).</summary>
    public string? MessageHtml { get; init; }

    public bool IsRead { get; init; }

    public string TypeLabel { get; init; } = string.Empty;

    public string Icon { get; init; } = "fa-bell";

    public string Tone { get; init; } = "neutral";

    public string WhenText { get; init; } = string.Empty;

    public string WhenTitle { get; init; } = string.Empty;

    public string DayGroup { get; init; } = string.Empty;

    public bool CanAcceptRequest { get; init; }

    public bool CanRejectRequest { get; init; }

    public string AcceptConfirmMessage { get; init; } = "قبول هذا الطلب؟";

    public bool RequiresRejectReason { get; init; }

    public bool CanMarkRead { get; init; } = true;
}

public sealed class NotificationTypeChoice
{
    public int Value { get; init; }

    public string Label { get; set; } = string.Empty;

    public int Count { get; init; }

    public int Unread { get; init; }
}

public sealed class NotificationDetailViewModel
{
    public int Id { get; init; }

    public string Title { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    /// <summary>نص التنبيه مع تمييز HTML آمن.</summary>
    public string? MessageHtml { get; init; }

    public string TypeLabel { get; init; } = string.Empty;

    public string Icon { get; init; } = "fa-bell";

    public string Tone { get; init; } = "neutral";

    public bool IsRead { get; init; }

    public string CreatedText { get; init; } = string.Empty;

    public string CreatedExact { get; init; } = string.Empty;

    public string? ReadText { get; init; }

    public string? TargetUrl { get; init; }

    public string TargetActionLabel { get; init; } = "الانتقال إلى المصدر";

    public string? RelatedStatusLabel { get; init; }

    public string RelatedStatusTone { get; init; } = "info";

    public string? RelatedSummary { get; init; }

    public IReadOnlyList<NotificationDetailFact> Facts { get; init; } = Array.Empty<NotificationDetailFact>();

    /// <summary>يظهر زر قبول الطلب عندما يكون الكيان المرتبط ما زال معلّقاً وقابلاً للمعالجة.</summary>
    public bool CanAcceptRequest { get; init; }

    public bool CanRejectRequest { get; init; }

    public string AcceptConfirmMessage { get; init; } = "قبول هذا الطلب؟";

    public string AcceptActionLabel { get; init; } = "قبول";

    public string RejectActionLabel { get; init; } = "رفض";

    public string DetailsActionLabel { get; init; } = "تفاصيل";

    /// <summary>يعرض صف أزرار قبول / رفض / تفاصيل لطلبات التغذية أو تغيير السرعة.</summary>
    public bool ShowActionTriad { get; init; }

    /// <summary>طلب سبب عند الرفض (مثل تغيير السرعة).</summary>
    public bool RequiresRejectReason { get; init; }

    /// <summary>تفاصيل طلب تغذية رصيد (فاتورة / طريقة تحويل / إشعار) إن وُجدت.</summary>
    public NotificationTopUpRequestPanel? TopUpRequest { get; init; }

    /// <summary>لوحة تفاصيل الطلب (تغذية / سرعة) داخل الصفحة.</summary>
    public NotificationRequestDetailsPanel? RequestDetails { get; init; }
}

public sealed class NotificationTopUpRequestPanel
{
    public int RequestId { get; init; }

    public string AmountText { get; init; } = string.Empty;

    public string? PaymentMethodName { get; init; }

    public string? ReferenceNumber { get; init; }

    public string? ReceiptImagePath { get; init; }

    public string? Notes { get; init; }

    public bool IsPending { get; init; }
}

public sealed class NotificationRequestDetailsPanel
{
    public string Title { get; init; } = "تفاصيل الطلب";

    public IReadOnlyList<NotificationDetailFact> Facts { get; init; } = Array.Empty<NotificationDetailFact>();

    public string? ReceiptImagePath { get; init; }

    public string? FullPageUrl { get; init; }

    public string FullPageLabel { get; init; } = "فتح الصفحة الكاملة";

    public bool IsPending { get; init; }
}

public sealed class NotificationDetailFact
{
    public required string Label { get; init; }

    public required string Value { get; init; }
}
