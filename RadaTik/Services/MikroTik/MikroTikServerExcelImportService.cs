using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services.MikroTik;

/// <summary>
/// تصدير واستيراد خوادم MikroTik من/إلى Excel أو CSV للشبكة المحددة.
/// </summary>
public sealed class MikroTikServerExcelImportService(
    ApplicationDbContext context,
    IMikroTikServerProvisionService provisionService,
    ILogger<MikroTikServerExcelImportService> logger)
    : ApplicationServiceBase(context), IMikroTikServerExcelImportService
{
    private const int MaxImportRows = 500;
    private const string PreferredSheetNameMarker = "خوادم";
    private const int DefaultPort = 8728;

    private static readonly Regex HostRegex = new(
        @"^((25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\.){3}(25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)$|^([a-zA-Z0-9]([a-zA-Z0-9\-]{0,61}[a-zA-Z0-9])?\.)+[a-zA-Z]{2,}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] NameHeaders =
        ["اسم الخادم", "اسم السيرفر", "الخادم", "السيرفر", "name", "server", "server_name"];
    private static readonly string[] HostHeaders =
        ["المضيف", "اسم المضيف", "العنوان", "host", "hostname", "ip", "address"];
    private static readonly string[] PortHeaders =
        ["المنفذ", "بورت", "port"];
    private static readonly string[] UserHeaders =
        ["اسم المستخدم", "المستخدم", "user", "username", "login"];
    private static readonly string[] PassHeaders =
        ["كلمة المرور", "كلمة السر", "الباسورد", "pass", "password", "pwd"];
    private static readonly string[] NotesHeaders =
        ["ملاحظات", "ملاحظة", "notes", "note", "comment"];
    private static readonly string[] UserIdHeaders =
        ["معرف المستخدم", "معرف", "userid", "user_id", "user id"];
    private static readonly string[] ActiveHeaders =
        ["نشط", "الحالة", "active", "isactive", "is_active", "status"];

    public byte[] BuildTemplateWorkbook()
    {
        using XLWorkbook wb = new XLWorkbook();
        IXLWorksheet ws = CreateSheetWithHeaders(wb);
        ws.Cell(2, 1).Value = "برج الشمال";
        ws.Cell(2, 2).Value = "192.168.1.1";
        ws.Cell(2, 3).Value = DefaultPort;
        ws.Cell(2, 4).Value = "admin";
        ws.Cell(2, 5).Value = "password";
        ws.Cell(2, 6).Value = string.Empty;
        ws.Cell(2, 7).Value = string.Empty;
        ws.Cell(2, 8).Value = "نعم";
        ws.Columns().AdjustToContents();

        using MemoryStream ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildExportWorkbookAsync(
        IReadOnlyCollection<int> networkIds,
        CancellationToken ct = default)
    {
        List<int> ids = networkIds?.Where(id => id > 0).Distinct().ToList() ?? [];
        using XLWorkbook wb = new XLWorkbook();
        IXLWorksheet ws = CreateSheetWithHeaders(wb);

        if (ids.Count == 0)
        {
            ws.Columns().AdjustToContents();
            using MemoryStream emptyMs = new MemoryStream();
            wb.SaveAs(emptyMs);
            return emptyMs.ToArray();
        }

        List<MikroTikServer> servers = await Db.MikroTikServers
            .AsNoTracking()
            .Where(s => s.NetworkId.HasValue && ids.Contains(s.NetworkId.Value))
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Host)
            .ToListAsync(ct);

        int row = 2;
        foreach (MikroTikServer server in servers)
        {
            ws.Cell(row, 1).Value = server.Name ?? string.Empty;
            ws.Cell(row, 2).Value = server.Host ?? string.Empty;
            ws.Cell(row, 3).Value = server.Port;
            ws.Cell(row, 4).Value = SensitiveDataProtector.ToPlaintext(server.User) ?? server.User ?? string.Empty;
            ws.Cell(row, 5).Value = string.Empty;
            ws.Cell(row, 6).Value = server.Notes ?? string.Empty;
            ws.Cell(row, 7).Value = server.UserID ?? string.Empty;
            ws.Cell(row, 8).Value = server.IsActive ? "نعم" : "لا";
            row++;
        }

        ws.Columns().AdjustToContents();
        using MemoryStream ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<MikroTikServerExcelImportParseResult> ParseAsync(
        Stream fileStream,
        string fileName,
        int networkId,
        CancellationToken ct = default)
    {
        if (fileStream == null || !fileStream.CanRead)
        {
            return MikroTikServerExcelImportParseResult.Fail("الملف غير صالح.");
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
            logger.LogWarning(ex, "تعذر قراءة ملف استيراد خوادم MikroTik {FileName}", fileName);
            return MikroTikServerExcelImportParseResult.Fail(ex.Message);
        }

        if (rows.Count == 0)
        {
            return MikroTikServerExcelImportParseResult.Fail(
                (sheetNote != null ? sheetNote + " " : string.Empty) + "الملف لا يحتوي على صفوف بيانات.");
        }

        if (rows.Count > MaxImportRows)
        {
            return MikroTikServerExcelImportParseResult.Fail(
                $"عدد الصفوف أكبر من الحد المسموح ({MaxImportRows}). قسّم الملف ثم أعد المحاولة.");
        }

        var existing = await Db.MikroTikServers
            .AsNoTracking()
            .Where(s => s.NetworkId == networkId)
            .Select(s => new { s.Host, s.Port })
            .ToListAsync(ct);

        HashSet<string> existingKeys = existing
            .Select(x => BuildEndpointKey(x.Host, x.Port))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        int skipped = 0;
        int failed = 0;
        List<string> details = [];
        List<MikroTikServer> servers = [];
        HashSet<string> batchKeys = new(StringComparer.OrdinalIgnoreCase);
        int rowNumber = 1;

        foreach (Dictionary<string, string> row in rows)
        {
            rowNumber++;
            string? name = GetField(row, NameHeaders);
            string? host = GetField(row, HostHeaders);
            string? portRaw = GetField(row, PortHeaders);
            string? user = GetField(row, UserHeaders);
            string? pass = GetField(row, PassHeaders);
            string? notes = GetField(row, NotesHeaders);
            string? userId = GetField(row, UserIdHeaders);
            string? activeRaw = GetField(row, ActiveHeaders);

            if (IsCompletelyEmpty(name, host, portRaw, user, pass, notes, userId, activeRaw))
            {
                skipped++;
                continue;
            }

            List<string> rowErrors = [];
            string hostValue = (host ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(hostValue))
            {
                rowErrors.Add("اسم المضيف مطلوب");
            }
            else if (hostValue.Length > 100 || !HostRegex.IsMatch(hostValue))
            {
                rowErrors.Add("يرجى إدخال عنوان IP صالح أو اسم نطاق");
            }

            string nameValue = string.IsNullOrWhiteSpace(name) ? hostValue : name.Trim();
            if (string.IsNullOrWhiteSpace(nameValue) || nameValue.Length < 2)
            {
                rowErrors.Add("اسم الخادم مطلوب (حرفان على الأقل)");
            }
            else if (nameValue.Length > 100)
            {
                rowErrors.Add("اسم الخادم أطول من 100 حرف");
            }

            int port = DefaultPort;
            if (!string.IsNullOrWhiteSpace(portRaw))
            {
                if (!TryParseInt(portRaw, out port) || port is < 1 or > 65535)
                {
                    rowErrors.Add("المنفذ يجب أن يكون بين 1 و 65535");
                }
            }

            if (string.IsNullOrWhiteSpace(user))
            {
                rowErrors.Add("اسم المستخدم مطلوب");
            }
            else if (user.Trim().Length > 50)
            {
                rowErrors.Add("اسم المستخدم أطول من 50 حرف");
            }

            if (string.IsNullOrWhiteSpace(pass))
            {
                rowErrors.Add("كلمة المرور مطلوبة");
            }

            if (!string.IsNullOrWhiteSpace(notes) && notes.Trim().Length > 500)
            {
                rowErrors.Add("الملاحظات أطول من 500 حرف");
            }

            if (!string.IsNullOrWhiteSpace(userId) && userId.Trim().Length > 50)
            {
                rowErrors.Add("معرف المستخدم أطول من 50 حرف");
            }

            if (!TryParseActive(activeRaw, out bool isActive))
            {
                rowErrors.Add("قيمة «نشط» غير مفهومة (استخدم نعم/لا)");
            }

            if (rowErrors.Count > 0)
            {
                failed++;
                details.Add($"صف {rowNumber}: {string.Join("؛ ", rowErrors)}.");
                continue;
            }

            string key = BuildEndpointKey(hostValue, port);
            if (existingKeys.Contains(key) || !batchKeys.Add(key))
            {
                skipped++;
                details.Add($"صف {rowNumber}: الخادم {hostValue}:{port} موجود مسبقاً أو مكرر في الملف — تم التخطي.");
                continue;
            }

            DateTime now = DateTime.Now;
            servers.Add(new MikroTikServer
            {
                Name = nameValue,
                Host = hostValue,
                Port = port,
                User = user!.Trim(),
                Pass = pass!,
                Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
                UserID = string.IsNullOrWhiteSpace(userId) ? null : userId.Trim(),
                IsActive = isActive,
                NetworkId = networkId,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        string note = string.IsNullOrWhiteSpace(sheetNote) ? string.Empty : sheetNote.Trim() + " ";
        string message = servers.Count == 0
            ? note + $"لا توجد خوادم جديدة صالحة للاستيراد. تم تخطي {skipped} وفشل {failed}."
            : note + $"جاهز لإضافة {servers.Count} خادم. تم تخطي {skipped} وفشل التحقق من {failed}.";
        return MikroTikServerExcelImportParseResult.FromRows(message, rows.Count, skipped, failed, servers, details);
    }

    public async Task<MikroTikServerExcelImportResult> CommitAsync(
        IReadOnlyList<MikroTikServer> servers,
        int networkId,
        string actorUserId,
        CancellationToken ct = default)
    {
        if (servers == null || servers.Count == 0)
        {
            return MikroTikServerExcelImportResult.Fail("لا توجد خوادم صالحة للحفظ.");
        }

        if (string.IsNullOrWhiteSpace(actorUserId))
        {
            return MikroTikServerExcelImportResult.Fail("تعذر تحديد المستخدم المنفّذ.");
        }

        int added = 0;
        List<string> details = [];

        foreach (MikroTikServer server in servers)
        {
            MikroTikServerCreateResult result = await provisionService.CreateAsync(
                new MikroTikServerCreateCommand
                {
                    Server = server,
                    SelectedNetworkId = networkId,
                    ActorUserId = actorUserId
                },
                ct);

            if (!result.Success)
            {
                details.Add($"{server.Name} ({server.Host}:{server.Port}): {result.ErrorMessage}");
                if (result.InsufficientBalance || result.PricingNotConfigured || result.MissingCompanyNetwork)
                {
                    return MikroTikServerExcelImportResult.Fail(
                        added > 0
                            ? $"تم إضافة {added} خادم ثم توقف الاستيراد: {result.ErrorMessage}"
                            : result.ErrorMessage ?? "تعذر إكمال الاستيراد.",
                        details);
                }

                continue;
            }

            added++;
        }

        if (added == 0)
        {
            return MikroTikServerExcelImportResult.Fail(
                details.Count > 0
                    ? "تعذر إضافة أي خادم من الملف."
                    : "لا توجد خوادم صالحة للحفظ.",
                details);
        }

        return MikroTikServerExcelImportResult.Ok(
            $"تم إضافة {added} خادم من الملف.",
            added,
            chargeable: 0,
            chargedAmount: 0m,
            details);
    }

    private static IXLWorksheet CreateSheetWithHeaders(XLWorkbook wb)
    {
        IXLWorksheet ws = wb.Worksheets.Add(PreferredSheetNameMarker);
        ws.Cell(1, 1).Value = "اسم الخادم";
        ws.Cell(1, 2).Value = "المضيف";
        ws.Cell(1, 3).Value = "المنفذ";
        ws.Cell(1, 4).Value = "اسم المستخدم";
        ws.Cell(1, 5).Value = "كلمة المرور";
        ws.Cell(1, 6).Value = "ملاحظات";
        ws.Cell(1, 7).Value = "معرف المستخدم";
        ws.Cell(1, 8).Value = "نشط";
        ws.Row(1).Style.Font.Bold = true;
        ws.SheetView.FreezeRows(1);
        return ws;
    }

    private static string BuildEndpointKey(string? host, int port) =>
        $"{(host ?? string.Empty).Trim().ToLowerInvariant()}|{port}";

    private static bool IsCompletelyEmpty(params string?[] values) =>
        values.All(string.IsNullOrWhiteSpace);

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

    private static bool TryParseActive(string? raw, out bool isActive)
    {
        isActive = true;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        string value = NormalizeDigits(raw.Trim()).ToLowerInvariant();
        if (value is "نعم" or "yes" or "true" or "1" or "نشط" or "active" or "y")
        {
            isActive = true;
            return true;
        }

        if (value is "لا" or "no" or "false" or "0" or "غير نشط" or "inactive" or "n")
        {
            isActive = false;
            return true;
        }

        return false;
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
