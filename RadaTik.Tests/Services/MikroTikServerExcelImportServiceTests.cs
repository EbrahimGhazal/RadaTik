using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class MikroTikServerExcelImportServiceTests
{
    [Fact]
    public async Task BuildExportWorkbookAsync_WritesRequiredHeadersAndServerRows()
    {
        await using ApplicationDbContext db = CreateDb();
        SeedServer(db);
        Mock<IMikroTikServerProvisionService> provision = new();
        MikroTikServerExcelImportService sut = new(
            db,
            provision.Object,
            NullLogger<MikroTikServerExcelImportService>.Instance);

        byte[] bytes = await sut.BuildExportWorkbookAsync([1]);

        using XLWorkbook wb = new(new MemoryStream(bytes));
        IXLWorksheet ws = wb.Worksheet("خوادم");
        Assert.Equal("اسم الخادم", ws.Cell(1, 1).GetString());
        Assert.Equal("المضيف", ws.Cell(1, 2).GetString());
        Assert.Equal("المنفذ", ws.Cell(1, 3).GetString());
        Assert.Equal("اسم المستخدم", ws.Cell(1, 4).GetString());
        Assert.Equal("كلمة المرور", ws.Cell(1, 5).GetString());
        Assert.Equal("ملاحظات", ws.Cell(1, 6).GetString());
        Assert.Equal("معرف المستخدم", ws.Cell(1, 7).GetString());
        Assert.Equal("نشط", ws.Cell(1, 8).GetString());
        Assert.Equal("برج الشمال", ws.Cell(2, 1).GetString());
        Assert.Equal("192.168.1.10", ws.Cell(2, 2).GetString());
        Assert.Equal(8728, ws.Cell(2, 3).GetDouble());
        Assert.Equal("admin", ws.Cell(2, 4).GetString());
        Assert.Equal(string.Empty, ws.Cell(2, 5).GetString());
        Assert.Equal("نعم", ws.Cell(2, 8).GetString());
    }

    [Fact]
    public async Task ParseAsync_AcceptsExportedWorkbook()
    {
        await using ApplicationDbContext db = CreateDb();
        SeedServer(db);
        Mock<IMikroTikServerProvisionService> provision = new();
        MikroTikServerExcelImportService exporter = new(
            db,
            provision.Object,
            NullLogger<MikroTikServerExcelImportService>.Instance);
        byte[] exported = await exporter.BuildExportWorkbookAsync([1]);

        await using ApplicationDbContext emptyDb = CreateDb();
        emptyDb.Networks.Add(new Network { Id = 1, Name = "Net" });
        await emptyDb.SaveChangesAsync();
        MikroTikServerExcelImportService importer = new(
            emptyDb,
            provision.Object,
            NullLogger<MikroTikServerExcelImportService>.Instance);

        await using MemoryStream stream = new(exported);
        MikroTikServerExcelImportParseResult parsed = await importer.ParseAsync(stream, "خوادم.xlsx", 1);

        Assert.True(parsed.Success);
        Assert.Equal(0, parsed.ImportableCount);
        Assert.True(parsed.FailedCount >= 1);
        Assert.Contains(parsed.Details, d => d.Contains("كلمة المرور"));
    }

    [Fact]
    public async Task ParseAsync_SkipsDuplicateHostPortInSameNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        SeedServer(db);
        Mock<IMikroTikServerProvisionService> provision = new();
        MikroTikServerExcelImportService sut = new(
            db,
            provision.Object,
            NullLogger<MikroTikServerExcelImportService>.Instance);

        using XLWorkbook wb = new();
        IXLWorksheet ws = wb.Worksheets.Add("خوادم");
        ws.Cell(1, 1).Value = "اسم الخادم";
        ws.Cell(1, 2).Value = "المضيف";
        ws.Cell(1, 3).Value = "المنفذ";
        ws.Cell(1, 4).Value = "اسم المستخدم";
        ws.Cell(1, 5).Value = "كلمة المرور";
        ws.Cell(2, 1).Value = "مكرر";
        ws.Cell(2, 2).Value = "192.168.1.10";
        ws.Cell(2, 3).Value = 8728;
        ws.Cell(2, 4).Value = "admin";
        ws.Cell(2, 5).Value = "x";
        using MemoryStream ms = new();
        wb.SaveAs(ms);
        ms.Position = 0;

        MikroTikServerExcelImportParseResult parsed = await sut.ParseAsync(ms, "dup.xlsx", 1);

        Assert.True(parsed.Success);
        Assert.Equal(0, parsed.ImportableCount);
        Assert.Equal(1, parsed.SkippedCount);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }

    private static void SeedServer(ApplicationDbContext db)
    {
        db.Networks.Add(new Network { Id = 1, Name = "Net" });
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 11,
            Name = "برج الشمال",
            Host = "192.168.1.10",
            Port = 8728,
            User = "admin",
            Pass = "secret",
            IsActive = true,
            NetworkId = 1,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        });
        db.SaveChanges();
    }
}
