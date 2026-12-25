using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadaTik.Migrations;

/// <summary>
/// اللقطة السابقة لم تتحدث بعد هجرات SQL اليدوية. هذه الهجرة تسجّل النموذج الحالي
/// وتضيف الكائن فقط إذا كان ناقصاً، لأن الإنتاج والقواعد الحالية تملك هذه الأعمدة والجداول.
/// </summary>
public partial class SyncPendingModelChanges : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanySettings', N'UnifiedSubscriptionEndDay') IS NULL
                ALTER TABLE [dbo].[CompanySettings] ADD [UnifiedSubscriptionEndDay] int NULL;
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanySettings', N'UnifiedSubscriptionEndDayEnabled') IS NULL
                ALTER TABLE [dbo].[CompanySettings] ADD [UnifiedSubscriptionEndDayEnabled] bit NOT NULL
                    CONSTRAINT [DF_CompanySettings_UnifiedSubscriptionEndDayEnabled] DEFAULT (0);
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanySettings', N'UnifiedSubscriptionEndHour') IS NULL
                ALTER TABLE [dbo].[CompanySettings] ADD [UnifiedSubscriptionEndHour] int NULL;
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanySettings', N'UnifiedSubscriptionEndMinute') IS NULL
                ALTER TABLE [dbo].[CompanySettings] ADD [UnifiedSubscriptionEndMinute] int NULL;
            """);

        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'BillableMonths') IS NULL
                ALTER TABLE [dbo].[ClientPaymentIntents] ADD [BillableMonths] int NULL;
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'ChannelKey') IS NULL
                ALTER TABLE [dbo].[ClientPaymentIntents] ADD [ChannelKey] nvarchar(40) NOT NULL
                    CONSTRAINT [DF_ClientPaymentIntents_ChannelKey] DEFAULT (N'ShamCash');
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'CyclePrice') IS NULL
                ALTER TABLE [dbo].[ClientPaymentIntents] ADD [CyclePrice] decimal(18,2) NULL;
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'PaymentUrl') IS NULL
                ALTER TABLE [dbo].[ClientPaymentIntents] ADD [PaymentUrl] nvarchar(500) NULL;
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'PlatformFee') IS NULL
                ALTER TABLE [dbo].[ClientPaymentIntents] ADD [PlatformFee] decimal(18,2) NULL;
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'ProviderBillNo') IS NULL
                ALTER TABLE [dbo].[ClientPaymentIntents] ADD [ProviderBillNo] nvarchar(120) NULL;
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'RenewalNet') IS NULL
                ALTER TABLE [dbo].[ClientPaymentIntents] ADD [RenewalNet] decimal(18,2) NULL;
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'SkipCollectionCommission') IS NULL
                ALTER TABLE [dbo].[ClientPaymentIntents] ADD [SkipCollectionCommission] bit NOT NULL
                    CONSTRAINT [DF_ClientPaymentIntents_SkipCollectionCommission] DEFAULT (0);
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'ProviderBillNo') IS NOT NULL
               AND NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_ClientPaymentIntents_ProviderBillNo'
                      AND object_id = OBJECT_ID(N'dbo.ClientPaymentIntents'))
            BEGIN
                CREATE UNIQUE INDEX [IX_ClientPaymentIntents_ProviderBillNo]
                    ON [dbo].[ClientPaymentIntents] ([ProviderBillNo])
                    WHERE [ProviderBillNo] IS NOT NULL;
            END
            """);

        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.NativePushDevices', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[NativePushDevices] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [UserId] nvarchar(450) NOT NULL,
                    [Token] nvarchar(512) NOT NULL,
                    [Platform] nvarchar(20) NOT NULL,
                    [AppKind] nvarchar(32) NOT NULL,
                    [UpdatedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_NativePushDevices_UpdatedAtUtc] DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT [PK_NativePushDevices] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_NativePushDevices_AspNetUsers_UserId]
                        FOREIGN KEY ([UserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX [IX_NativePushDevices_Token] ON [dbo].[NativePushDevices] ([Token]);
                CREATE INDEX [IX_NativePushDevices_UserId] ON [dbo].[NativePushDevices] ([UserId]);
            END
            """);

        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.PlatformRevenueLedgerEntries', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[PlatformRevenueLedgerEntries] (
                    [Id] int NOT NULL IDENTITY,
                    [Amount] decimal(18,2) NOT NULL,
                    [Currency] int NOT NULL,
                    [PreviousBalance] decimal(18,2) NOT NULL,
                    [NewBalance] decimal(18,2) NOT NULL,
                    [ClientPaymentIntentId] int NULL,
                    [ProviderTxnId] nvarchar(120) NULL,
                    [Source] nvarchar(60) NOT NULL,
                    [CreatedByUserId] nvarchar(450) NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [Notes] nvarchar(1000) NULL,
                    CONSTRAINT [PK_PlatformRevenueLedgerEntries] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_PlatformRevenueLedgerEntries_ClientPaymentIntents]
                        FOREIGN KEY ([ClientPaymentIntentId]) REFERENCES [dbo].[ClientPaymentIntents] ([Id])
                        ON DELETE SET NULL
                );
                CREATE INDEX [IX_PlatformRevenueLedgerEntries_CreatedAt]
                    ON [dbo].[PlatformRevenueLedgerEntries] ([CreatedAt]);
                CREATE INDEX [IX_PlatformRevenueLedgerEntries_ClientPaymentIntentId]
                    ON [dbo].[PlatformRevenueLedgerEntries] ([ClientPaymentIntentId]);
            END
            """);

        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ShamCashApiSettlementRecords', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ShamCashApiSettlementRecords] (
                    [Id] int NOT NULL IDENTITY,
                    [ClientPaymentIntentId] int NOT NULL,
                    [CompanyNetworkId] int NOT NULL,
                    [ProviderBillNo] nvarchar(120) NOT NULL,
                    [ProviderTxnId] nvarchar(120) NULL,
                    [RenewalNet] decimal(18,2) NOT NULL,
                    [PlatformFee] decimal(18,2) NOT NULL,
                    [TotalPaid] decimal(18,2) NOT NULL,
                    [Currency] int NOT NULL,
                    [CompanyWalletTransactionId] int NULL,
                    [PlatformRevenueLedgerEntryId] int NULL,
                    [Status] int NOT NULL,
                    [RawEventJson] nvarchar(max) NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [SettledAt] datetime2 NULL,
                    [Notes] nvarchar(500) NULL,
                    CONSTRAINT [PK_ShamCashApiSettlementRecords] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ShamCashApiSettlements_Intents]
                        FOREIGN KEY ([ClientPaymentIntentId]) REFERENCES [dbo].[ClientPaymentIntents] ([Id])
                        ON DELETE NO ACTION,
                    CONSTRAINT [FK_ShamCashApiSettlements_Networks]
                        FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id])
                        ON DELETE NO ACTION,
                    CONSTRAINT [FK_ShamCashApiSettlements_PlatformLedger]
                        FOREIGN KEY ([PlatformRevenueLedgerEntryId]) REFERENCES [dbo].[PlatformRevenueLedgerEntries] ([Id])
                        ON DELETE SET NULL
                );
                CREATE UNIQUE INDEX [IX_ShamCashApiSettlements_IntentId]
                    ON [dbo].[ShamCashApiSettlementRecords] ([ClientPaymentIntentId]);
                CREATE UNIQUE INDEX [IX_ShamCashApiSettlements_ProviderTxnId]
                    ON [dbo].[ShamCashApiSettlementRecords] ([ProviderTxnId])
                    WHERE [ProviderTxnId] IS NOT NULL;
                CREATE INDEX [IX_ShamCashApiSettlements_BillNo]
                    ON [dbo].[ShamCashApiSettlementRecords] ([ProviderBillNo]);
            END
            """);

        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ShamCashApiAuditLogs', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ShamCashApiAuditLogs] (
                    [Id] bigint NOT NULL IDENTITY,
                    [Direction] nvarchar(40) NOT NULL,
                    [Endpoint] nvarchar(80) NOT NULL,
                    [BillNo] nvarchar(120) NULL,
                    [ClientPaymentIntentId] int NULL,
                    [HttpStatus] int NULL,
                    [ResultCode] int NULL,
                    [PayloadSummary] nvarchar(max) NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    CONSTRAINT [PK_ShamCashApiAuditLogs] PRIMARY KEY ([Id])
                );
                CREATE INDEX [IX_ShamCashApiAuditLogs_CreatedAt]
                    ON [dbo].[ShamCashApiAuditLogs] ([CreatedAt]);
                CREATE INDEX [IX_ShamCashApiAuditLogs_BillNo]
                    ON [dbo].[ShamCashApiAuditLogs] ([BillNo]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // هذه الكائنات أُنشئت بهجرات سابقة أو بإصلاح الأعمدة. التراجع لا يحذفها.
    }
}
