using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.MaintenancePricing;
using RadaTik.ViewModels.Maintenance;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceTransparencyService(
    ApplicationDbContext db,
    IClientListQueryService clientListQuery,
    ISubscriberFaultDiagnosisService faultDiagnosis,
    IMaintenancePricingService pricing,
    IClientVipPolicyService vipPolicy,
    ILogger<CustomerServiceTransparencyService> logger)
    : ICustomerServiceTransparencyService
{
    public async Task<CustomerServiceTransparencyBrief> BuildBriefAsync(
        int clientId,
        int networkId,
        bool runLiveDiagnosis,
        string? actorUserId,
        CancellationToken ct = default)
    {
        Client? client = await db.Clients.AsNoTracking()
            .Include(c => c.Profile)
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (client == null)
        {
            return new CustomerServiceTransparencyBrief
            {
                ClientId = clientId,
                GuidanceArabic = "تعذر تحميل بيانات المشترك.",
                CardArabic = "لا تتوفر بطاقة شفافية حالياً."
            };
        }

        ClientLiveSessionInfo live = await clientListQuery.GetClientLiveSessionAsync(
            networkId, client, forceRefresh: false, ct);

        string conn;
        string? offline = null;
        if (!live.Ready)
        {
            conn = "جاري التحقق من الاتصال…";
        }
        else if (live.IsConnected)
        {
            conn = "متصل الآن"
                   + (string.IsNullOrEmpty(live.ConnectedServersDisplay)
                       ? string.Empty
                       : $" · {live.ConnectedServersDisplay}");
        }
        else
        {
            offline = ClientOfflineDuration.FormatArabicLabel(client.IsActive, false, client.LastSeenOnlineUtc);
            conn = string.IsNullOrEmpty(offline) ? "غير متصل" : $"غير متصل · {offline}";
        }

        bool expired = client.AccountExpirationDate.HasValue
                       && client.AccountExpirationDate.Value.Date < DateTime.Today;
        string accountLabel = !client.IsActive
            ? "معطّل"
            : expired
                ? "منتهٍ"
                : "نشط";

        string? expLabel = null;
        if (client.AccountExpirationDate.HasValue)
        {
            DateTime exp = client.AccountExpirationDate.Value.Date;
            int days = (exp - DateTime.Today).Days;
            expLabel = days < 0
                ? $"منتهٍ منذ {Math.Abs(days)} يوم ({exp:yyyy/MM/dd})"
                : days == 0
                    ? $"ينتهي اليوم ({exp:yyyy/MM/dd})"
                    : $"يتبقى {days} يوم ({exp:yyyy/MM/dd})";
        }

        List<PricedMaintenanceOptionViewModel> priced = [];
        try
        {
            priced = await pricing.LoadPricedSolutionOptionsAsync(client.NetworkId ?? networkId, ct);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "maintenance prices for transparency failed");
        }

        SubscriberFaultDiagnosisDto? diagnosis = null;
        if (runLiveDiagnosis
            && client.IsActive
            && !expired
            && live.Ready
            && !live.IsConnected)
        {
            diagnosis = await TryDiagnoseAsync(clientId, networkId, actorUserId, ct);
        }

        string? suggestedLabel = diagnosis?.SuggestedMaintenanceLabel;
        decimal? suggestedPrice = null;
        List<CustomerServicePriceQuote> quotes = priced
            .Take(8)
            .Select(p =>
            {
                bool suggested = !string.IsNullOrWhiteSpace(suggestedLabel)
                                 && string.Equals(p.DisplayName, suggestedLabel, StringComparison.Ordinal);
                if (suggested)
                {
                    suggestedPrice = p.AmountSYP;
                }

                return new CustomerServicePriceQuote
                {
                    Label = p.DisplayName,
                    AmountSyp = p.AmountSYP,
                    IsSuggested = suggested
                };
            })
            .ToList();

        if (suggestedPrice == null
            && diagnosis?.SuggestedMaintenanceType is string typeName
            && Enum.TryParse(typeName, ignoreCase: true, out MaintenanceType mt))
        {
            PricedMaintenanceOptionViewModel? match = priced.FirstOrDefault(p => p.MaintenanceType == mt);
            if (match != null)
            {
                suggestedPrice = match.AmountSYP;
                suggestedLabel ??= match.DisplayName;
                quotes = quotes.Select(q => q.Label == match.DisplayName
                    ? new CustomerServicePriceQuote
                    {
                        Label = q.Label,
                        AmountSyp = q.AmountSyp,
                        IsSuggested = true
                    }
                    : q).ToList();
            }
        }

        var openMaint = await db.MaintenanceRequests.AsNoTracking()
            .Where(m => m.ClientId == clientId
                        && m.Status != MaintenanceRequestStatus.Completed
                        && m.Status != MaintenanceRequestStatus.Rejected
                        && m.Status != MaintenanceRequestStatus.Cancelled)
            .OrderByDescending(m => m.RequestDate)
            .Select(m => new { m.Id, m.Status })
            .FirstOrDefaultAsync(ct);

        var openSpeed = await db.SpeedChangeRequests.AsNoTracking()
            .Where(s => s.ClientId == clientId && s.Status == SpeedChangeRequestStatus.Pending)
            .OrderByDescending(s => s.RequestDate)
            .Select(s => new { s.Id })
            .FirstOrDefaultAsync(ct);

        (_, _, decimal renewTotal) = await vipPolicy.ApplyMonthlyPriceAsync(client, ct);
        decimal? renew = renewTotal > 0m ? renewTotal : client.Profile?.PriceWithVAT;
        string guidance = BuildGuidance(
            client.IsActive,
            expired,
            live.Ready,
            live.IsConnected,
            diagnosis,
            openMaint?.Id,
            renew,
            client.Balance);

        var brief = new CustomerServiceTransparencyBrief
        {
            ClientId = client.Id,
            ClientName = client.Name ?? client.UserName ?? $"#{client.Id}",
            UserName = client.UserName,
            IsActive = client.IsActive,
            AccountStatusLabel = accountLabel,
            AccountExpirationDate = client.AccountExpirationDate,
            ExpirationLabel = expLabel,
            ProfileName = client.Profile?.Name,
            RenewalPriceWithVat = renew is > 0 ? renew : null,
            WalletBalance = client.Balance,
            LiveReady = live.Ready,
            IsConnected = live.Ready ? live.IsConnected : null,
            ConnectionLabel = conn,
            OfflineLabel = offline,
            DiagnosisCauseLabel = diagnosis is { Success: true } ? diagnosis.CauseLabel : null,
            DiagnosisConfidenceLabel = diagnosis is { Success: true } ? diagnosis.ConfidenceLabel : null,
            DiagnosisSummary = diagnosis is { Success: true } ? diagnosis.Summary : null,
            DiagnosisSuggestedAction = diagnosis is { Success: true } ? diagnosis.SuggestedAction : null,
            SuggestedMaintenanceLabel = suggestedLabel,
            SuggestedEstimateSyp = suggestedPrice,
            PriceQuotes = quotes,
            OpenMaintenanceId = openMaint?.Id,
            OpenMaintenanceStatus = openMaint != null ? FormatMaintStatus(openMaint.Status) : null,
            OpenSpeedChangeId = openSpeed?.Id,
            GuidanceArabic = guidance,
            CardArabic = string.Empty
        };

        return brief with { CardArabic = FormatCardArabic(brief) };
    }

    public async Task<SubscriberFaultDiagnosisDto?> TryDiagnoseAsync(
        int clientId,
        int networkId,
        string? actorUserId,
        CancellationToken ct = default)
    {
        try
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            SubscriberFaultDiagnosisDto dto = await faultDiagnosis.DiagnoseAsync(
                clientId, networkId, led: null, actorUserId, timeout.Token);
            return dto.Success ? dto : dto;
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Portal/CS diagnosis timed out for client {ClientId}", clientId);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Portal/CS diagnosis failed for client {ClientId}", clientId);
            return null;
        }
    }

    public string FormatDiagnosisArabic(SubscriberFaultDiagnosisDto diagnosis, decimal? estimateSyp)
    {
        var sb = new StringBuilder();
        sb.AppendLine("🔍 تشخيص أولي للشفافية");
        if (!string.IsNullOrWhiteSpace(diagnosis.CauseLabel))
        {
            sb.Append("• السبب المحتمل: ").Append(diagnosis.CauseLabel);
            if (!string.IsNullOrWhiteSpace(diagnosis.ConfidenceLabel))
            {
                sb.Append(" (ثقة: ").Append(diagnosis.ConfidenceLabel).Append(')');
            }

            sb.AppendLine();
        }

        if (!string.IsNullOrWhiteSpace(diagnosis.Summary))
        {
            sb.Append("• الملخص: ").AppendLine(diagnosis.Summary.Trim());
        }

        if (!string.IsNullOrWhiteSpace(diagnosis.SuggestedAction))
        {
            sb.Append("• ماذا تفعل الآن: ").AppendLine(diagnosis.SuggestedAction.Trim());
        }

        if (!string.IsNullOrWhiteSpace(diagnosis.SuggestedMaintenanceLabel))
        {
            sb.Append("• إن لزم زيارة فنية: ").Append(diagnosis.SuggestedMaintenanceLabel);
            if (estimateSyp.HasValue)
            {
                sb.Append(" — تقدير تقريبي ").Append(estimateSyp.Value.ToString("N0")).Append(" ل.س");
            }

            sb.AppendLine();
            sb.AppendLine("القيمة تقديرية حسب تسعير الشركة وقد تتغير بعد المعاينة.");
        }

        return sb.ToString().Trim();
    }

    public string FormatEstimatesArabic(IReadOnlyList<CustomerServicePriceQuote> quotes, string? highlightLabel)
    {
        if (quotes.Count == 0)
        {
            return "لا تتوفر أسعار صيانة معلنة لهذه الشبكة حالياً. يمكنك طلب زيارة وسنوضّح التكلفة قبل التنفيذ.";
        }

        var sb = new StringBuilder();
        sb.AppendLine("💰 تقديرات مالية معلنة (شفافية)");
        foreach (CustomerServicePriceQuote q in quotes.Take(6))
        {
            string mark = q.IsSuggested
                          || (!string.IsNullOrWhiteSpace(highlightLabel)
                              && string.Equals(q.Label, highlightLabel, StringComparison.Ordinal))
                ? " ← مقترح لحالتك"
                : string.Empty;
            sb.Append("• ").Append(q.Label).Append(": ").Append(q.AmountSyp.ToString("N0")).Append(" ل.س")
                .AppendLine(mark);
        }

        sb.AppendLine("الأسعار استرشادية حسب جدول الشركة؛ التكلفة النهائية بعد تشخيص الفني.");
        return sb.ToString().Trim();
    }

    private static string FormatCardArabic(CustomerServiceTransparencyBrief b)
    {
        var sb = new StringBuilder();
        sb.AppendLine("📋 بطاقة شفافية الاشتراك");
        sb.Append("• المشترك: ").Append(b.ClientName);
        if (!string.IsNullOrWhiteSpace(b.UserName))
        {
            sb.Append(" (").Append(b.UserName).Append(')');
        }

        sb.AppendLine();
        sb.Append("• حالة الحساب: ").AppendLine(b.AccountStatusLabel);
        if (!string.IsNullOrWhiteSpace(b.ExpirationLabel))
        {
            sb.Append("• الاشتراك: ").AppendLine(b.ExpirationLabel);
        }

        if (!string.IsNullOrWhiteSpace(b.ProfileName))
        {
            sb.Append("• الباقة: ").Append(b.ProfileName);
            if (b.RenewalPriceWithVat.HasValue)
            {
                sb.Append(" — تجديد ").Append(b.RenewalPriceWithVat.Value.ToString("N0")).Append(" ل.س");
            }

            sb.AppendLine();
        }

        sb.Append("• رصيد المحفظة: ").Append(b.WalletBalance.ToString("N0")).AppendLine(" ل.س");
        sb.Append("• الاتصال: ").AppendLine(b.ConnectionLabel);

        if (!string.IsNullOrWhiteSpace(b.DiagnosisCauseLabel))
        {
            sb.Append("• تشخيص أولي: ").Append(b.DiagnosisCauseLabel);
            if (!string.IsNullOrWhiteSpace(b.DiagnosisConfidenceLabel))
            {
                sb.Append(" (").Append(b.DiagnosisConfidenceLabel).Append(')');
            }

            sb.AppendLine();
        }

        if (b.SuggestedEstimateSyp.HasValue && !string.IsNullOrWhiteSpace(b.SuggestedMaintenanceLabel))
        {
            sb.Append("• تقدير زيارة («")
                .Append(b.SuggestedMaintenanceLabel)
                .Append("»): ")
                .Append(b.SuggestedEstimateSyp.Value.ToString("N0"))
                .AppendLine(" ل.س تقريباً");
        }

        if (b.OpenMaintenanceId.HasValue)
        {
            sb.Append("• طلب صيانة مفتوح: #")
                .Append(b.OpenMaintenanceId.Value)
                .Append(" — ")
                .AppendLine(b.OpenMaintenanceStatus ?? "قيد المتابعة");
        }

        if (b.OpenSpeedChangeId.HasValue)
        {
            sb.Append("• طلب تغيير سرعة معلّق: #").AppendLine(b.OpenSpeedChangeId.Value.ToString());
        }

        if (!string.IsNullOrWhiteSpace(b.GuidanceArabic))
        {
            sb.AppendLine();
            sb.Append("💡 ").Append(b.GuidanceArabic);
        }

        return sb.ToString().Trim();
    }

    private static string BuildGuidance(
        bool isActive,
        bool expired,
        bool liveReady,
        bool isConnected,
        SubscriberFaultDiagnosisDto? diagnosis,
        int? openMaintId,
        decimal? renewPrice,
        decimal balance)
    {
        if (openMaintId.HasValue)
        {
            return $"لديك طلب صيانة #{openMaintId.Value} قيد المتابعة — يمكنك سؤالي عن حالته بدل فتح طلب جديد.";
        }

        if (!isActive || expired)
        {
            if (renewPrice is > 0 && balance >= renewPrice)
            {
                return "يبدو أن السبب اشتراك/حساب وليس عطلاً فنياً. يمكنك التجديد من المحفظة فوراً.";
            }

            return "يبدو أن السبب اشتراك/حساب. جدّد من بوابة العميل أو نقطة التحصيل ثم أعد المحاولة.";
        }

        if (liveReady && isConnected)
        {
            return "الاتصال على الشبكة سليم حالياً. إن استمرت المشكلة أعد تشغيل الراوتر، أو اطلب تقديراً/صيانة.";
        }

        if (diagnosis is { Success: true } && !string.IsNullOrWhiteSpace(diagnosis.SuggestedAction))
        {
            return diagnosis.SuggestedAction.Trim();
        }

        if (liveReady && !isConnected)
        {
            return "غير متصل على الشبكة. تحقق من الكهرباء والكابل، ثم اطلب تشخيصاً أو فتح صيانة بشفافية التكلفة.";
        }

        return "صف مشكلتك باختصار، أو استخدم الأزرار السريعة: تشخيص، تقدير تكلفة، طلب صيانة.";
    }

    private static string FormatMaintStatus(MaintenanceRequestStatus status) => status switch
    {
        MaintenanceRequestStatus.Pending => "بانتظار المعاينة",
        MaintenanceRequestStatus.Accepted => "مقبول",
        MaintenanceRequestStatus.InProgress => "قيد التنفيذ",
        MaintenanceRequestStatus.Completed => "مكتمل",
        MaintenanceRequestStatus.Rejected => "مرفوض",
        MaintenanceRequestStatus.Cancelled => "ملغي",
        _ => status.ToString()
    };
}
