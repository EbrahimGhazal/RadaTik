using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Models;

namespace RadaTik.Services.Profiles;

/// <summary>
/// تصدير واستيراد بروفايلات السرعة من/إلى Excel أو CSV للشبكة الحالية.
/// </summary>
public sealed class ProfileExcelImportService(
    ApplicationDbContext context,
    ILogger<ProfileExcelImportService> logger)
    : ApplicationServiceBase(context), IProfileExcelImportService
{
    private const int MaxImportRows = 1000;
    private const string PreferredSheetNameMarker = "بروفايلات";

    private static readonly string[] NameHeaders =
        ["اسم البروفايل", "البروفايل", "الاسم", "name", "profile", "profile_name"];
    private static readonly string[] ServerHeaders =
        ["اسم الخادم", "الخادم", "السيرفر", "اسم السيرفر", "server", "server_name", "mikrotik"];
    private static readonly string[] DescriptionHeaders =
        ["الوصف", "وصف", "description", "desc"];
    private static readonly string[] TypeHeaders =
        ["النوع", "نوع البروفايل", "type", "profile_type"];
    private static readonly string[] BillingHeaders =
        ["دورة الفاتورة", "دورة الفوترة", "الفوترة", "billing", "billing_cycle", "cycle"];
    private static readonly string[] PriceHeaders =
        ["السعر", "السعر الأساسي", "price", "amount"];
    private static readonly string[] DownloadHeaders =
        ["سرعة التنزيل", "التنزيل", "download", "download_speed", "rx"];
    private static readonly string[] DownloadUnitHeaders =
        ["وحدة التنزيل", "وحدة سرعة التنزيل", "download_unit", "download_speed_unit"];
    private static readonly string[] UploadHeaders =
        ["سرعة الرفع", "الرفع", "upload", "upload_speed", "tx"];
    private static readonly string[] UploadUnitHeaders =
        ["وحدة الرفع", "وحدة سرعة الرفع", "upload_unit", "upload_speed_unit"];
    private static readonly string[] DataLimitHeaders =
        ["حد البيانات", "البيانات", "data_limit", "datalimit", "gb"];
    private static readonly string[] TimeLimitHeaders =
        ["حد الوقت", "الوقت", "time_limit", "timelimit", "hours"];
    private static readonly string[] MinDevicesHeaders =
        ["الأجهزة الأدنى", "عدد الأجهزة الأدنى", "min_devices", "mindevices"];
    private static readonly string[] MaxDevicesHeaders =
        ["الأجهزة الأقصى", "عدد الأجهزة الأقصى", "max_devices", "maxdevices"];
    private static readonly string[] MaxUsersHeaders =
        ["الحد الأقصى للمستخدمين", "المستخدمين", "max_users", "maxusers"];
    private static readonly string[] ActiveHeaders =
        ["مفعل", "نشط", "الحالة", "active", "isactive", "is_active"];
    private static readonly string[] NewClientsHeaders =
        ["للعملاء الجدد", "عملاء جدد", "new_clients", "isfornewclients"];
    private static readonly string[] VisibleHeaders =
        ["ظاهر للمشترك", "الظهور", "visible", "isvisibletosubscriber"];
    private static readonly string[] DisplayOrderHeaders =
        ["ترتيب العرض", "الترتيب", "display_order", "order"];
    private static readonly string[] RateLimitHeaders =
        ["rate limit", "معدل السرعة", "mikrotik_rate_limit", "ratelimit"];
    private static readonly string[] LocalAddressHeaders =
        ["local address", "العنوان المحلي", "mikrotik_local_address", "localaddress"];
    private static readonly string[] RemoteAddressHeaders =
        ["remote address", "العنوان البعيد", "mikrotik_remote_address", "remoteaddress"];
    private static readonly string[] OnlyOneHeaders =
        ["only one", "اتصال واحد", "mikrotik_only_one", "onlyone"];
    private static readonly string[] ServiceHeaders =
        ["service", "الخدمة", "mikrotik_service"];

    public byte[] BuildTemplateWorkbook()
    {
        using XLWorkbook wb = new XLWorkbook();
        IXLWorksheet ws = CreateSheetWithHeaders(wb);
        ws.Cell(2, 1).Value = "10M";
        ws.Cell(2, 2).Value = "اسم الخادم كما هو في النظام";
        ws.Cell(2, 3).Value = "باقة إنترنت 10 ميجا";
        ws.Cell(2, 4).Value = "Internet";
        ws.Cell(2, 5).Value = "Monthly";
        ws.Cell(2, 6).Value = 25000;
        ws.Cell(2, 7).Value = 10;
        ws.Cell(2, 8).Value = "Mbps";
        ws.Cell(2, 9).Value = 10;
        ws.Cell(2, 10).Value = "Mbps";
        ws.Cell(2, 11).Value = 0;
        ws.Cell(2, 12).Value = 0;
        ws.Cell(2, 13).Value = 1;
        ws.Cell(2, 14).Value = 1;
        ws.Cell(2, 15).Value = 1;
        ws.Cell(2, 16).Value = "نعم";
        ws.Cell(2, 17).Value = "نعم";
        ws.Cell(2, 18).Value = "نعم";
        ws.Cell(2, 19).Value = 0;
        ws.Cell(2, 20).Value = "10M/10M";
        ws.Cell(2, 21).Value = string.Empty;
        ws.Cell(2, 22).Value = string.Empty;
        ws.Cell(2, 23).Value = "نعم";
        ws.Cell(2, 24).Value = "pppoe";
        ws.Columns().AdjustToContents();

        using MemoryStream ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildExportWorkbookAsync(
        int networkId,
        int? serverId = null,
        CancellationToken ct = default)
    {
        IQueryable<Profile> query = Db.Profiles
            .AsNoTracking()
            .Include(p => p.MikroTikServer)
            .Where(p => p.NetworkId == networkId);

        if (serverId is > 0)
        {
            query = query.Where(p => p.MikroTikServerId == serverId.Value);
        }

        List<Profile> profiles = await query
            .OrderBy(p => p.Name)
            .ThenBy(p => p.MikroTikServerId)
            .ToListAsync(ct);

        using XLWorkbook wb = new XLWorkbook();
        IXLWorksheet ws = CreateSheetWithHeaders(wb);
        int row = 2;
        foreach (Profile profile in profiles)
        {
            ws.Cell(row, 1).Value = profile.Name ?? string.Empty;
            ws.Cell(row, 2).Value = profile.MikroTikServer?.Name ?? string.Empty;
            ws.Cell(row, 3).Value = profile.Description ?? string.Empty;
            ws.Cell(row, 4).Value = profile.Type.ToString();
            ws.Cell(row, 5).Value = profile.BillingCycle.ToString();
            ws.Cell(row, 6).Value = profile.Price;
            ws.Cell(row, 7).Value = profile.DownloadSpeed;
            ws.Cell(row, 8).Value = profile.DownloadSpeedUnit.ToString();
            if (profile.UploadSpeed.HasValue)
            {
                ws.Cell(row, 9).Value = profile.UploadSpeed.Value;
            }

            if (profile.UploadSpeedUnit.HasValue)
            {
                ws.Cell(row, 10).Value = profile.UploadSpeedUnit.Value.ToString();
            }

            if (profile.DataLimit.HasValue)
            {
                ws.Cell(row, 11).Value = profile.DataLimit.Value;
            }

            if (profile.TimeLimit.HasValue)
            {
                ws.Cell(row, 12).Value = profile.TimeLimit.Value;
            }

            ws.Cell(row, 13).Value = profile.MinDevices;
            ws.Cell(row, 14).Value = profile.MaxDevices;
            ws.Cell(row, 15).Value = profile.MaxUsers;
            ws.Cell(row, 16).Value = BoolToYesNo(profile.IsActive);
            ws.Cell(row, 17).Value = BoolToYesNo(profile.IsForNewClients);
            ws.Cell(row, 18).Value = BoolToYesNo(profile.IsVisibleToSubscriber);
            ws.Cell(row, 19).Value = profile.DisplayOrder;
            ws.Cell(row, 20).Value = profile.MikroTikRateLimit ?? string.Empty;
            ws.Cell(row, 21).Value = profile.MikroTikLocalAddress ?? string.Empty;
            ws.Cell(row, 22).Value = profile.MikroTikRemoteAddress ?? string.Empty;
            ws.Cell(row, 23).Value = BoolToYesNo(profile.MikroTikOnlyOne);
            ws.Cell(row, 24).Value = profile.MikroTikService ?? "pppoe";
            row++;
        }

        ws.Columns().AdjustToContents();
        using MemoryStream ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<ProfileExcelImportParseResult> ParseAsync(
        Stream fileStream,
        string fileName,
        int networkId,
        int? defaultServerId = null,
        CancellationToken ct = default)
    {
        if (fileStream == null || !fileStream.CanRead)
        {
            return ProfileExcelImportParseResult.Fail("الملف غير صالح.");
        }

        string ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        List<Dictionary<string, string>> rows;
        string? sheetNote;
        try
        {
            if (ext is ".xlsx" or ".xlsm")
            {
                (rows, sheetNote) = ReadExcelRows(fileStream);
            }
            else if (ext is ".csv" or ".txt")
            {
                rows = ReadCsvRows(fileStream);
                sheetNote = "ملف CSV لا يحتوي أوراقاً متعددة؛ تم قراءة الملف كاملاً.";
            }
            else
            {
                throw new InvalidOperationException("صيغة الملف غير مدعومة. استخدم Excel (.xlsx) أو CSV.");
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر قراءة ملف استيراد البروفايلات {FileName}", fileName);
            return ProfileExcelImportParseResult.Fail(ex.Message);
        }

        if (rows.Count == 0)
        {
            return ProfileExcelImportParseResult.Fail(
                (sheetNote != null ? sheetNote + " " : string.Empty) + "الملف لا يحتوي على صفوف بيانات.");
        }

        if (rows.Count > MaxImportRows)
        {
            return ProfileExcelImportParseResult.Fail(
                $"عدد الصفوف أكبر من الحد المسموح ({MaxImportRows}). قسّم الملف ثم أعد المحاولة.");
        }

        List<MikroTikServer> servers = await Db.MikroTikServers
            .AsNoTracking()
            .Where(s => s.IsActive && s.NetworkId == networkId)
            .Select(s => new MikroTikServer { Id = s.Id, Name = s.Name, NetworkId = s.NetworkId })
            .ToListAsync(ct);

        if (servers.Count == 0)
        {
            return ProfileExcelImportParseResult.Fail("لا يوجد خادم MikroTik في الشبكة الحالية لربط البروفايلات به.");
        }

        Dictionary<string, MikroTikServer> serversByName = servers
            .Where(s => !string.IsNullOrWhiteSpace(s.Name))
            .GroupBy(s => s.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        MikroTikServer? defaultServer = defaultServerId is > 0
            ? servers.FirstOrDefault(s => s.Id == defaultServerId.Value)
            : null;

        var existing = await Db.Profiles
            .AsNoTracking()
            .Where(p => p.NetworkId == networkId)
            .Select(p => new { p.Name, p.MikroTikServerId })
            .ToListAsync(ct);

        HashSet<string> existingKeys = existing
            .Where(x => !string.IsNullOrWhiteSpace(x.Name))
            .Select(x => BuildProfileKey(x.Name!, x.MikroTikServerId))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        int skipped = 0;
        int failed = 0;
        List<string> details = [];
        List<Profile> profiles = [];
        HashSet<string> batchKeys = new(StringComparer.OrdinalIgnoreCase);
        int rowNumber = 1;

        foreach (Dictionary<string, string> row in rows)
        {
            rowNumber++;
            string? name = GetField(row, NameHeaders);
            string? serverName = GetField(row, ServerHeaders);
            string? description = GetField(row, DescriptionHeaders);
            string? typeRaw = GetField(row, TypeHeaders);
            string? billingRaw = GetField(row, BillingHeaders);
            string? priceRaw = GetField(row, PriceHeaders);
            string? downloadRaw = GetField(row, DownloadHeaders);
            string? downloadUnitRaw = GetField(row, DownloadUnitHeaders);
            string? uploadRaw = GetField(row, UploadHeaders);
            string? uploadUnitRaw = GetField(row, UploadUnitHeaders);
            string? dataLimitRaw = GetField(row, DataLimitHeaders);
            string? timeLimitRaw = GetField(row, TimeLimitHeaders);
            string? minDevicesRaw = GetField(row, MinDevicesHeaders);
            string? maxDevicesRaw = GetField(row, MaxDevicesHeaders);
            string? maxUsersRaw = GetField(row, MaxUsersHeaders);
            string? activeRaw = GetField(row, ActiveHeaders);
            string? newClientsRaw = GetField(row, NewClientsHeaders);
            string? visibleRaw = GetField(row, VisibleHeaders);
            string? displayOrderRaw = GetField(row, DisplayOrderHeaders);
            string? rateLimit = GetField(row, RateLimitHeaders);
            string? localAddress = GetField(row, LocalAddressHeaders);
            string? remoteAddress = GetField(row, RemoteAddressHeaders);
            string? onlyOneRaw = GetField(row, OnlyOneHeaders);
            string? service = GetField(row, ServiceHeaders);

            if (IsCompletelyEmpty(
                    name, serverName, description, typeRaw, billingRaw, priceRaw, downloadRaw,
                    downloadUnitRaw, uploadRaw, uploadUnitRaw, dataLimitRaw, timeLimitRaw,
                    minDevicesRaw, maxDevicesRaw, maxUsersRaw, activeRaw, newClientsRaw,
                    visibleRaw, displayOrderRaw, rateLimit, localAddress, remoteAddress,
                    onlyOneRaw, service))
            {
                skipped++;
                continue;
            }

            List<string> rowErrors = [];
            if (string.IsNullOrWhiteSpace(name) || name.Trim().Length < 1)
            {
                rowErrors.Add("اسم البروفايل مطلوب");
            }
            else if (name.Trim().Length > 100)
            {
                rowErrors.Add("اسم البروفايل أطول من 100 حرف");
            }

            MikroTikServer? server = null;
            if (!string.IsNullOrWhiteSpace(serverName))
            {
                if (!serversByName.TryGetValue(serverName.Trim(), out server))
                {
                    rowErrors.Add($"لا يوجد خادم باسم «{serverName.Trim()}» في الشبكة الحالية");
                }
            }
            else if (defaultServer != null)
            {
                server = defaultServer;
            }
            else
            {
                rowErrors.Add("اسم الخادم مطلوب");
            }

            if (!TryParseProfileType(typeRaw, out ProfileType type))
            {
                rowErrors.Add("نوع البروفايل غير صالح");
            }

            if (!TryParseBillingCycle(billingRaw, out BillingCycle billingCycle))
            {
                rowErrors.Add("دورة الفاتورة غير صالحة");
            }

            if (!TryParseDecimal(priceRaw, out decimal price) || price < 0 || price > 1_000_000)
            {
                rowErrors.Add("السعر يجب أن يكون بين 0 و 1,000,000");
            }

            if (!TryParseInt(downloadRaw, out int downloadSpeed) || downloadSpeed < 1)
            {
                rowErrors.Add("سرعة التنزيل مطلوبة ويجب أن تكون أكبر من صفر");
            }

            if (!TryParseSpeedUnit(downloadUnitRaw, out SpeedUnit downloadUnit, allowEmpty: true))
            {
                rowErrors.Add("وحدة سرعة التنزيل غير صالحة");
            }

            int? uploadSpeed = null;
            SpeedUnit? uploadUnit = null;
            if (!string.IsNullOrWhiteSpace(uploadRaw))
            {
                if (!TryParseInt(uploadRaw, out int parsedUpload) || parsedUpload < 1)
                {
                    rowErrors.Add("سرعة الرفع يجب أن تكون أكبر من صفر");
                }
                else
                {
                    uploadSpeed = parsedUpload;
                }
            }

            if (!TryParseSpeedUnit(uploadUnitRaw, out SpeedUnit parsedUploadUnit, allowEmpty: true))
            {
                rowErrors.Add("وحدة سرعة الرفع غير صالحة");
            }
            else if (!string.IsNullOrWhiteSpace(uploadUnitRaw))
            {
                uploadUnit = parsedUploadUnit;
            }

            decimal? dataLimit = null;
            if (!string.IsNullOrWhiteSpace(dataLimitRaw))
            {
                if (!TryParseDecimal(dataLimitRaw, out decimal parsedData) || parsedData < 0)
                {
                    rowErrors.Add("حد البيانات غير صالح");
                }
                else
                {
                    dataLimit = parsedData;
                }
            }

            int? timeLimit = null;
            if (!string.IsNullOrWhiteSpace(timeLimitRaw))
            {
                if (!TryParseInt(timeLimitRaw, out int parsedTime) || parsedTime < 0 || parsedTime > 744)
                {
                    rowErrors.Add("حد الوقت يجب أن يكون بين 0 و 744");
                }
                else
                {
                    timeLimit = parsedTime;
                }
            }

            int minDevices = 1;
            if (!string.IsNullOrWhiteSpace(minDevicesRaw)
                && (!TryParseInt(minDevicesRaw, out minDevices) || minDevices < 0 || minDevices > 100))
            {
                rowErrors.Add("عدد الأجهزة الأدنى غير صالح");
            }

            int maxDevices = 1;
            if (!string.IsNullOrWhiteSpace(maxDevicesRaw)
                && (!TryParseInt(maxDevicesRaw, out maxDevices) || maxDevices < 1 || maxDevices > 100))
            {
                rowErrors.Add("عدد الأجهزة الأقصى غير صالح");
            }

            int maxUsers = 1;
            if (!string.IsNullOrWhiteSpace(maxUsersRaw)
                && (!TryParseInt(maxUsersRaw, out maxUsers) || maxUsers < 1 || maxUsers > 1000))
            {
                rowErrors.Add("الحد الأقصى للمستخدمين غير صالح");
            }

            if (!TryParseBool(activeRaw, out bool isActive, defaultValue: true))
            {
                rowErrors.Add("قيمة «مفعل» غير مفهومة");
            }

            if (!TryParseBool(newClientsRaw, out bool isForNewClients, defaultValue: true))
            {
                rowErrors.Add("قيمة «للعملاء الجدد» غير مفهومة");
            }

            if (!TryParseBool(visibleRaw, out bool isVisible, defaultValue: true))
            {
                rowErrors.Add("قيمة «ظاهر للمشترك» غير مفهومة");
            }

            int displayOrder = 0;
            if (!string.IsNullOrWhiteSpace(displayOrderRaw)
                && !TryParseInt(displayOrderRaw, out displayOrder))
            {
                rowErrors.Add("ترتيب العرض غير صالح");
            }

            if (!TryParseBool(onlyOneRaw, out bool onlyOne, defaultValue: true))
            {
                rowErrors.Add("قيمة Only One غير مفهومة");
            }

            if (rowErrors.Count > 0)
            {
                failed++;
                details.Add($"صف {rowNumber}: {string.Join("؛ ", rowErrors)}.");
                continue;
            }

            string nameTrim = name!.Trim();
            string key = BuildProfileKey(nameTrim, server!.Id);
            if (existingKeys.Contains(key) || !batchKeys.Add(key))
            {
                skipped++;
                details.Add($"صف {rowNumber}: البروفايل «{nameTrim}» موجود مسبقاً على الخادم «{server.Name}» — تم التخطي.");
                continue;
            }

            DateTime now = DateTime.Now;
            profiles.Add(new Profile
            {
                Name = nameTrim,
                Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                Type = type,
                BillingCycle = billingCycle,
                Price = price,
                DownloadSpeed = downloadSpeed,
                DownloadSpeedUnit = downloadUnit,
                UploadSpeed = uploadSpeed,
                UploadSpeedUnit = uploadUnit,
                DataLimit = dataLimit,
                TimeLimit = timeLimit,
                MinDevices = minDevices,
                MaxDevices = Math.Max(minDevices, maxDevices),
                MaxUsers = maxUsers,
                IsActive = isActive,
                IsForNewClients = isForNewClients,
                IsVisibleToSubscriber = isVisible,
                DisplayOrder = displayOrder,
                MikroTikRateLimit = string.IsNullOrWhiteSpace(rateLimit) ? null : rateLimit.Trim(),
                MikroTikLocalAddress = string.IsNullOrWhiteSpace(localAddress) ? null : localAddress.Trim(),
                MikroTikRemoteAddress = string.IsNullOrWhiteSpace(remoteAddress) ? null : remoteAddress.Trim(),
                MikroTikOnlyOne = onlyOne,
                MikroTikService = string.IsNullOrWhiteSpace(service) ? "pppoe" : service.Trim(),
                MikroTikServerId = server.Id,
                NetworkId = networkId,
                IsSyncedWithMikroTik = false,
                CreatedDate = now,
                UpdatedDate = now
            });
        }

        string note = string.IsNullOrWhiteSpace(sheetNote) ? string.Empty : sheetNote.Trim() + " ";
        string message = profiles.Count == 0
            ? note + $"لا توجد بروفايلات جديدة صالحة للاستيراد. تم تخطي {skipped} وفشل {failed}."
            : note + $"جاهز لإضافة {profiles.Count} بروفايل. تم تخطي {skipped} وفشل التحقق من {failed}.";
        return ProfileExcelImportParseResult.FromRows(message, rows.Count, skipped, failed, profiles, details);
    }

    public async Task<ProfileExcelImportResult> CommitAsync(
        IReadOnlyList<Profile> profiles,
        decimal vatPercentage,
        CancellationToken ct = default)
    {
        if (profiles == null || profiles.Count == 0)
        {
            return ProfileExcelImportResult.Fail("لا توجد بروفايلات صالحة للحفظ.");
        }

        decimal vat = Math.Clamp(vatPercentage, 0m, 100m);
        DateTime now = DateTime.Now;
        foreach (Profile profile in profiles)
        {
            profile.VATPercentage = vat;
            profile.UpdatedDate = now;
            if (profile.CreatedDate == default)
            {
                profile.CreatedDate = now;
            }
        }

        Db.Profiles.AddRange(profiles);
        await Db.SaveChangesAsync(ct);
        return ProfileExcelImportResult.Ok($"تم إضافة {profiles.Count} بروفايل من الملف.", profiles.Count);
    }

    private static IXLWorksheet CreateSheetWithHeaders(XLWorkbook wb)
    {
        IXLWorksheet ws = wb.Worksheets.Add(PreferredSheetNameMarker);
        string[] headers =
        [
            "اسم البروفايل", "اسم الخادم", "الوصف", "النوع", "دورة الفاتورة", "السعر",
            "سرعة التنزيل", "وحدة التنزيل", "سرعة الرفع", "وحدة الرفع",
            "حد البيانات", "حد الوقت", "الأجهزة الأدنى", "الأجهزة الأقصى", "الحد الأقصى للمستخدمين",
            "مفعل", "للعملاء الجدد", "ظاهر للمشترك", "ترتيب العرض",
            "Rate Limit", "Local Address", "Remote Address", "Only One", "Service"
        ];
        for (int i = 0; i < headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
        }

        ws.Row(1).Style.Font.Bold = true;
        ws.SheetView.FreezeRows(1);
        return ws;
    }

    private static string BuildProfileKey(string name, int serverId) =>
        $"{name.Trim().ToLowerInvariant()}|{serverId}";

    private static string BoolToYesNo(bool value) => value ? "نعم" : "لا";

    private static bool IsCompletelyEmpty(params string?[] values) =>
        values.All(string.IsNullOrWhiteSpace);

    private static bool TryParseProfileType(string? raw, out ProfileType type)
    {
        type = ProfileType.Internet;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        string value = NormalizeDigits(raw.Trim()).ToLowerInvariant();
        if (Enum.TryParse(value, ignoreCase: true, out ProfileType parsed))
        {
            type = parsed;
            return true;
        }

        switch (value)
        {
            case "إنترنت":
            case "انترنت":
            case "internet":
                type = ProfileType.Internet;
                return true;
            case "iptv":
            case "بث":
            case "تلفزيون":
                type = ProfileType.IPTV;
                return true;
            case "voip":
            case "صوت":
                type = ProfileType.VoIP;
                return true;
            case "باقة":
            case "bundle":
            case "حزمة":
                type = ProfileType.Bundle;
                return true;
            case "مخصص":
            case "custom":
                type = ProfileType.Custom;
                return true;
            default:
                return false;
        }
    }

    private static bool TryParseBillingCycle(string? raw, out BillingCycle cycle)
    {
        cycle = BillingCycle.Monthly;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        string value = NormalizeDigits(raw.Trim()).ToLowerInvariant();
        if (Enum.TryParse(value, ignoreCase: true, out BillingCycle parsed))
        {
            cycle = parsed;
            return true;
        }

        (bool ok, BillingCycle mapped) = value switch
        {
            "يومي" or "daily" => (true, BillingCycle.Daily),
            "أسبوعي" or "اسبوعي" or "weekly" => (true, BillingCycle.Weekly),
            "شهري" or "monthly" => (true, BillingCycle.Monthly),
            "ربع سنوي" or "quarterly" => (true, BillingCycle.Quarterly),
            "نصف سنوي" or "semiannual" or "semi-annual" => (true, BillingCycle.SemiAnnual),
            "سنوي" or "annual" or "yearly" => (true, BillingCycle.Annual),
            "مرة واحدة" or "onetime" or "one-time" or "one_time" => (true, BillingCycle.OneTime),
            _ => (false, BillingCycle.Monthly)
        };
        cycle = mapped;
        return ok;
    }

    private static bool TryParseSpeedUnit(string? raw, out SpeedUnit unit, bool allowEmpty)
    {
        unit = SpeedUnit.Mbps;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return allowEmpty;
        }

        string value = NormalizeDigits(raw.Trim()).ToLowerInvariant();
        if (Enum.TryParse(value, ignoreCase: true, out SpeedUnit parsed))
        {
            unit = parsed;
            return true;
        }

        return value switch
        {
            "kbps" or "ك" or "كيلو" => Assign(SpeedUnit.Kbps, out unit),
            "mbps" or "م" or "ميجا" => Assign(SpeedUnit.Mbps, out unit),
            "gbps" or "ج" or "جيجا" => Assign(SpeedUnit.Gbps, out unit),
            _ => false
        };

        static bool Assign(SpeedUnit value, out SpeedUnit target)
        {
            target = value;
            return true;
        }
    }

    private static bool TryParseBool(string? raw, out bool value, bool defaultValue)
    {
        value = defaultValue;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        string normalized = NormalizeDigits(raw.Trim()).ToLowerInvariant();
        if (normalized is "نعم" or "yes" or "true" or "1" or "مفعل" or "نشط" or "y")
        {
            value = true;
            return true;
        }

        if (normalized is "لا" or "no" or "false" or "0" or "غير مفعل" or "غير نشط" or "n")
        {
            value = false;
            return true;
        }

        return false;
    }

    private static bool TryParseInt(string? raw, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string normalized = NormalizeDigits(raw.Trim());
        if (normalized.Contains('.') || normalized.Contains(','))
        {
            if (double.TryParse(normalized.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
            {
                value = (int)Math.Round(d);
                return true;
            }
        }

        return int.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryParseDecimal(string? raw, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string normalized = NormalizeDigits(raw.Trim()).Replace('،', '.').Replace(',', '.');
        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private static string NormalizeDigits(string value)
    {
        StringBuilder sb = new(value.Length);
        foreach (char ch in value)
        {
            if (ch is >= '٠' and <= '٩')
            {
                sb.Append((char)('0' + (ch - '٠')));
            }
            else if (ch is >= '۰' and <= '۹')
            {
                sb.Append((char)('0' + (ch - '۰')));
            }
            else
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    private static (List<Dictionary<string, string>> Rows, string SheetNote) ReadExcelRows(Stream stream)
    {
        using XLWorkbook workbook = new(stream);
        List<IXLWorksheet> sheets = workbook.Worksheets.Where(w => w.Visibility == XLWorksheetVisibility.Visible).ToList();
        if (sheets.Count == 0)
        {
            throw new InvalidOperationException("الملف لا يحتوي على أوراق عمل ظاهرة.");
        }

        IXLWorksheet worksheet;
        string sheetNote;
        if (sheets.Count == 1)
        {
            worksheet = sheets[0];
            sheetNote = $"تم استخدام الورقة «{worksheet.Name}».";
        }
        else
        {
            IXLWorksheet? matched = sheets.FirstOrDefault(w =>
                w.Name.Contains(PreferredSheetNameMarker, StringComparison.OrdinalIgnoreCase));
            worksheet = matched ?? sheets[0];
            sheetNote = matched == null
                ? $"الملف يحتوي {sheets.Count} أوراق؛ تم استخدام الورقة الأولى «{worksheet.Name}»."
                : $"تم اختيار الورقة «{worksheet.Name}».";
        }

        IXLRange? used = worksheet.RangeUsed();
        if (used == null)
        {
            return ([], sheetNote + " الورقة فارغة.");
        }

        int firstRow = used.FirstRow().RowNumber();
        int lastRow = used.LastRow().RowNumber();
        int firstCol = used.FirstColumn().ColumnNumber();
        int lastCol = used.LastColumn().ColumnNumber();
        Dictionary<int, string> headers = new();
        for (int col = firstCol; col <= lastCol; col++)
        {
            string header = NormalizeHeader(GetCellText(worksheet.Cell(firstRow, col)));
            if (!string.IsNullOrWhiteSpace(header))
            {
                headers[col] = header;
            }
        }

        if (headers.Count == 0)
        {
            throw new InvalidOperationException(sheetNote + " تعذر قراءة عناوين الأعمدة.");
        }

        List<Dictionary<string, string>> rows = [];
        for (int row = firstRow + 1; row <= lastRow; row++)
        {
            Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
            bool any = false;
            foreach ((int col, string header) in headers)
            {
                string value = GetCellText(worksheet.Cell(row, col));
                any |= !string.IsNullOrWhiteSpace(value);
                map[header] = value;
            }

            if (any)
            {
                rows.Add(map);
            }
        }

        return (rows, sheetNote);
    }

    private static List<Dictionary<string, string>> ReadCsvRows(Stream stream)
    {
        using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        string? headerLine = reader.ReadLine();
        if (string.IsNullOrWhiteSpace(headerLine))
        {
            return [];
        }

        char sep = headerLine.Contains(';') && !headerLine.Contains(',') ? ';' : ',';
        string[] headers = SplitCsvLine(headerLine, sep).Select(NormalizeHeader).ToArray();
        List<Dictionary<string, string>> rows = [];
        while (!reader.EndOfStream)
        {
            string? line = reader.ReadLine();
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            string[] values = SplitCsvLine(line, sep);
            Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
            bool any = false;
            for (int i = 0; i < headers.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(headers[i]))
                {
                    continue;
                }

                string value = i < values.Length ? values[i].Trim().Trim('"') : string.Empty;
                any |= !string.IsNullOrWhiteSpace(value);
                map[headers[i]] = value;
            }

            if (any)
            {
                rows.Add(map);
            }
        }

        return rows;
    }

    private static string[] SplitCsvLine(string line, char sep)
    {
        List<string> parts = [];
        StringBuilder current = new();
        bool inQuotes = false;
        foreach (char ch in line)
        {
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (ch == sep && !inQuotes)
            {
                parts.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(ch);
        }

        parts.Add(current.ToString());
        return parts.ToArray();
    }

    private static string GetCellText(IXLCell cell)
    {
        if (cell.TryGetValue(out double number))
        {
            return number.ToString(CultureInfo.InvariantCulture);
        }

        return cell.GetString()?.Trim() ?? string.Empty;
    }

    private static string NormalizeHeader(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return string.Empty;
        }

        string value = header.Trim().ToLowerInvariant().Replace('\u0640', ' ');
        return Regex.Replace(value, @"\s+", " ");
    }

    private static string? GetField(Dictionary<string, string> row, string[] aliases)
    {
        foreach (string alias in aliases)
        {
            string key = NormalizeHeader(alias);
            if (row.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        foreach ((string header, string value) in row)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            foreach (string alias in aliases)
            {
                string a = NormalizeHeader(alias);
                if (header == a || header.StartsWith(a + " ", StringComparison.OrdinalIgnoreCase))
                {
                    return value.Trim();
                }
            }
        }

        return null;
    }
}
