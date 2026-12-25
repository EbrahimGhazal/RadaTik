using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services;
using Xunit;

namespace RadaTik.Tests.Services;

public class MaterialInvoiceLedgerTests
{
    [Fact]
    public async Task CashSale_PostsCashAgainstRevenue_AndKeepsDiary()
    {
        await using ApplicationDbContext db = CreateDb();
        MaterialInvoiceAccountingService service = CreateService(db);
        MaterialSalesInvoice invoice = await SaveSalesInvoice(db, 150m);

        MaterialInvoiceAccountingResult result = await service.SyncSalesPaymentAsync(
            invoice, "user-1", isPaid: true, linkWallet: false);

        Assert.True(result.Success);
        Assert.NotNull(invoice.MoneyDiaryEntryId);
        JournalEntry entry = Assert.Single(await PostedAsync(db, JournalSourceType.MaterialSales, invoice.Id));
        Assert.Equal("SAL-" + invoice.Id, entry.ReferenceNumber);
        Assert.Equal(150m, Debit(entry, CompanyAccountingService.CashAccountCode));
        Assert.Equal(150m, Credit(entry, CompanyAccountingService.SalesRevenueAccountCode));
    }

    [Fact]
    public async Task WalletSale_PostsWalletWithoutDiaryOrCash()
    {
        await using ApplicationDbContext db = CreateDb();
        MaterialInvoiceAccountingService service = CreateService(db);
        MaterialSalesInvoice invoice = await SaveSalesInvoice(db, 80m);

        MaterialInvoiceAccountingResult result = await service.SyncSalesPaymentAsync(
            invoice, "user-1", isPaid: true, linkWallet: true);

        Assert.True(result.Success);
        Assert.Null(invoice.MoneyDiaryEntryId);
        Assert.Null(invoice.CashBoxDepositId);
        JournalEntry entry = Assert.Single(await PostedAsync(db, JournalSourceType.MaterialSales, invoice.Id));
        Assert.Equal(80m, Debit(entry, CompanyAccountingService.WalletAccountCode));
        Assert.Equal(80m, Credit(entry, CompanyAccountingService.SalesRevenueAccountCode));
    }

    [Fact]
    public async Task RepeatingCashSale_DoesNotDuplicateThePostedEntry()
    {
        await using ApplicationDbContext db = CreateDb();
        MaterialInvoiceAccountingService service = CreateService(db);
        MaterialSalesInvoice invoice = await SaveSalesInvoice(db, 40m);

        Assert.True((await service.SyncSalesPaymentAsync(invoice, "user-1", true, false)).Success);
        Assert.True((await service.SyncSalesPaymentAsync(invoice, "user-1", true, false)).Success);

        Assert.Single(await PostedAsync(db, JournalSourceType.MaterialSales, invoice.Id));
    }

    [Fact]
    public async Task UnpaidSale_CancelsCashEntry_AndPostsAccrual()
    {
        await using ApplicationDbContext db = CreateDb();
        MaterialInvoiceAccountingService service = CreateService(db);
        MaterialSalesInvoice invoice = await SaveSalesInvoice(db, 40m);

        Assert.True((await service.SyncSalesPaymentAsync(invoice, "user-1", true, false)).Success);
        Assert.True((await service.SyncSalesPaymentAsync(invoice, "user-1", false, false)).Success);

        Assert.Empty(await PostedAsync(db, JournalSourceType.MaterialSales, invoice.Id));
        JournalEntry accrual = Assert.Single(await PostedAsync(db, JournalSourceType.MaterialSalesAccrual, invoice.Id));
        Assert.Equal(40m, Debit(accrual, CompanyAccountingService.AccountsReceivableAccountCode));
        Assert.Equal(40m, Credit(accrual, CompanyAccountingService.SalesRevenueAccountCode));
    }

    [Fact]
    public async Task CashPurchase_PostsExpenseAgainstCash()
    {
        await using ApplicationDbContext db = CreateDb();
        db.CashBoxes.Add(new CashBox
        {
            OwnerType = CashBoxOwnerType.Network,
            OwnerId = 7,
            Balance = 500m,
            BalanceUsd = 0m,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        });
        await db.SaveChangesAsync();

        MaterialInvoiceAccountingService service = CreateService(db);
        MaterialPurchaseInvoice invoice = new()
        {
            CompanyNetworkId = 7,
            InvoiceDate = new DateTime(2026, 10, 6),
            SupplierName = "مورد",
            TotalAmount = 90m,
            Currency = PricingCurrency.SYP_New,
            IsPaid = true
        };
        db.MaterialPurchaseInvoices.Add(invoice);
        await db.SaveChangesAsync();

        MaterialInvoiceAccountingResult result = await service.SyncPurchasePaymentAsync(
            invoice, "user-1", isPaid: true, linkWallet: false);

        Assert.True(result.Success, result.ErrorMessage);
        JournalEntry entry = Assert.Single(await PostedAsync(db, JournalSourceType.MaterialPurchase, invoice.Id));
        Assert.Equal(90m, Debit(entry, CompanyAccountingService.InventoryAccountCode));
        Assert.Equal(90m, Credit(entry, CompanyAccountingService.CashAccountCode));
    }

    [Fact]
    public async Task UnpaidPurchase_PostsInventoryAgainstAccountsPayable()
    {
        await using ApplicationDbContext db = CreateDb();
        MaterialInvoiceAccountingService service = CreateService(db);
        MaterialPurchaseInvoice invoice = new()
        {
            CompanyNetworkId = 7,
            InvoiceDate = new DateTime(2026, 10, 6),
            SupplierName = "مورد",
            TotalAmount = 55m,
            Currency = PricingCurrency.SYP_New,
            IsPaid = false
        };
        db.MaterialPurchaseInvoices.Add(invoice);
        await db.SaveChangesAsync();

        MaterialInvoiceAccountingResult result = await service.SyncPurchasePaymentAsync(
            invoice, "user-1", isPaid: false, linkWallet: false);

        Assert.True(result.Success, result.ErrorMessage);
        JournalEntry entry = Assert.Single(await PostedAsync(db, JournalSourceType.MaterialPurchaseAccrual, invoice.Id));
        Assert.Equal(55m, Debit(entry, CompanyAccountingService.InventoryAccountCode));
        Assert.Equal(55m, Credit(entry, CompanyAccountingService.AccountsPayableAccountCode));
    }

    [Fact]
    public async Task SaleWithUnitCost_PostsCogsAgainstInventory()
    {
        await using ApplicationDbContext db = CreateDb();
        MaterialInvoiceAccountingService service = CreateService(db);
        MaterialSalesInvoice invoice = await SaveSalesInvoice(db, 100m, unitCost: 40m, quantity: 2m);

        MaterialInvoiceAccountingResult result = await service.SyncSalesPaymentAsync(
            invoice, "user-1", isPaid: true, linkWallet: false);

        Assert.True(result.Success, result.ErrorMessage);
        JournalEntry sale = Assert.Single(await PostedAsync(db, JournalSourceType.MaterialSales, invoice.Id));
        Assert.Equal(100m, Debit(sale, CompanyAccountingService.CashAccountCode));
        JournalEntry cogs = Assert.Single(await PostedAsync(db, JournalSourceType.MaterialSalesCogs, invoice.Id));
        Assert.Equal(80m, Debit(cogs, CompanyAccountingService.CogsAccountCode));
        Assert.Equal(80m, Credit(cogs, CompanyAccountingService.InventoryAccountCode));
    }

    [Fact]
    public async Task UnpaidSaleThenCollect_SettlesArWithoutCancellingRevenueAccrual()
    {
        await using ApplicationDbContext db = CreateDb();
        MaterialInvoiceAccountingService service = CreateService(db);
        MaterialSalesInvoice invoice = await SaveSalesInvoice(db, 60m);

        Assert.True((await service.SyncSalesPaymentAsync(invoice, "user-1", false, false)).Success);
        Assert.Single(await PostedAsync(db, JournalSourceType.MaterialSalesAccrual, invoice.Id));

        invoice.IsPaid = true;
        invoice.PaidAt = invoice.InvoiceDate;
        Assert.True((await service.SyncSalesPaymentAsync(invoice, "user-1", true, false)).Success);

        Assert.Single(await PostedAsync(db, JournalSourceType.MaterialSalesAccrual, invoice.Id));
        Assert.Empty(await PostedAsync(db, JournalSourceType.MaterialSales, invoice.Id));
        JournalEntry payment = Assert.Single(await PostedAsync(db, JournalSourceType.MaterialSalesPayment, invoice.Id));
        Assert.Equal(60m, Debit(payment, CompanyAccountingService.CashAccountCode));
        Assert.Equal(60m, Credit(payment, CompanyAccountingService.AccountsReceivableAccountCode));
    }

    [Fact]
    public async Task UnpaidPurchaseThenPay_SettlesApWithoutRepostingInventory()
    {
        await using ApplicationDbContext db = CreateDb();
        db.CashBoxes.Add(new CashBox
        {
            OwnerType = CashBoxOwnerType.Network,
            OwnerId = 7,
            Balance = 500m,
            BalanceUsd = 0m,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        });
        await db.SaveChangesAsync();

        MaterialInvoiceAccountingService service = CreateService(db);
        MaterialPurchaseInvoice invoice = new()
        {
            CompanyNetworkId = 7,
            InvoiceDate = new DateTime(2026, 10, 6),
            SupplierName = "مورد",
            TotalAmount = 70m,
            Currency = PricingCurrency.SYP_New,
            IsPaid = false
        };
        db.MaterialPurchaseInvoices.Add(invoice);
        await db.SaveChangesAsync();

        Assert.True((await service.SyncPurchasePaymentAsync(invoice, "user-1", false, false)).Success);
        JournalEntry accrual = Assert.Single(await PostedAsync(db, JournalSourceType.MaterialPurchaseAccrual, invoice.Id));
        Assert.Equal(70m, Debit(accrual, CompanyAccountingService.InventoryAccountCode));

        invoice.IsPaid = true;
        invoice.PaidAt = invoice.InvoiceDate;
        Assert.True((await service.SyncPurchasePaymentAsync(invoice, "user-1", true, false)).Success);

        Assert.Single(await PostedAsync(db, JournalSourceType.MaterialPurchaseAccrual, invoice.Id));
        Assert.Empty(await PostedAsync(db, JournalSourceType.MaterialPurchase, invoice.Id));
        JournalEntry payment = Assert.Single(await PostedAsync(db, JournalSourceType.MaterialPurchasePayment, invoice.Id));
        Assert.Equal(70m, Debit(payment, CompanyAccountingService.AccountsPayableAccountCode));
        Assert.Equal(70m, Credit(payment, CompanyAccountingService.CashAccountCode));
    }

    private static MaterialInvoiceAccountingService CreateService(ApplicationDbContext db) =>
        new(db, new CompanyAccountingService(db, new AccountingPeriodCloseService(db)));

    private static async Task<MaterialSalesInvoice> SaveSalesInvoice(
        ApplicationDbContext db,
        decimal amount,
        decimal unitCost = 0m,
        decimal quantity = 1m)
    {
        MaterialSalesInvoice invoice = new()
        {
            CompanyNetworkId = 7,
            InvoiceDate = new DateTime(2026, 10, 6),
            CustomerName = "عميل",
            TotalAmount = amount,
            Currency = PricingCurrency.SYP_New,
            IsPaid = true
        };
        db.MaterialSalesInvoices.Add(invoice);
        await db.SaveChangesAsync();

        if (unitCost > 0m)
        {
            WarehouseItem item = new()
            {
                CompanyNetworkId = 7,
                Name = "صنف",
                PurchasePrice = unitCost,
                IsActive = true
            };
            db.WarehouseItems.Add(item);
            await db.SaveChangesAsync();
            db.MaterialSalesInvoiceLines.Add(new MaterialSalesInvoiceLine
            {
                MaterialSalesInvoiceId = invoice.Id,
                WarehouseItemId = item.Id,
                PriceMode = MaterialSalePriceMode.Retail,
                Quantity = quantity,
                UnitPrice = amount / quantity,
                UnitCost = unitCost,
                LineTotal = amount
            });
            await db.SaveChangesAsync();
        }

        return invoice;
    }

    private static async Task<List<JournalEntry>> PostedAsync(
        ApplicationDbContext db,
        JournalSourceType sourceType,
        int sourceId) =>
        await db.JournalEntries
            .Include(entry => entry.Lines)
            .ThenInclude(line => line.ChartOfAccount)
            .Where(entry => entry.SourceType == sourceType
                && entry.SourceId == sourceId
                && entry.Status == JournalEntryStatus.Posted)
            .ToListAsync();

    private static decimal Debit(JournalEntry entry, string code) =>
        entry.Lines.Where(line => line.ChartOfAccount?.Code == code).Sum(line => line.Debit);

    private static decimal Credit(JournalEntry entry, string code) =>
        entry.Lines.Where(line => line.ChartOfAccount?.Code == code).Sum(line => line.Credit);

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
