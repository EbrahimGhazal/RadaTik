using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261123150000_AddClientPaymentIntentsAndSmartPaySettings")]
public partial class AddClientPaymentIntentsAndSmartPaySettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanySettings', N'SmartPayEnabled') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CompanySettings]
                    ADD [SmartPayEnabled] bit NOT NULL
                        CONSTRAINT [DF_CompanySettings_SmartPayEnabled] DEFAULT (0);
            END

            IF COL_LENGTH(N'dbo.CompanySettings', N'SmartPayAllocationPolicy') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CompanySettings]
                    ADD [SmartPayAllocationPolicy] int NOT NULL
                        CONSTRAINT [DF_CompanySettings_SmartPayAllocationPolicy] DEFAULT (1);
            END

            IF COL_LENGTH(N'dbo.CompanySettings', N'SmartIntentTtlMinutes') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CompanySettings]
                    ADD [SmartIntentTtlMinutes] int NOT NULL
                        CONSTRAINT [DF_CompanySettings_SmartIntentTtlMinutes] DEFAULT (60);
            END

            IF OBJECT_ID(N'dbo.ClientPaymentIntents', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ClientPaymentIntents] (
                    [Id] int NOT NULL IDENTITY,
                    [PublicCode] nvarchar(32) NOT NULL,
                    [ClientId] int NOT NULL,
                    [NetworkId] int NOT NULL,
                    [RecipientTarget] int NOT NULL,
                    [TargetCollectionPointAccountId] int NULL,
                    [ExpectedAmount] decimal(18,2) NOT NULL,
                    [Currency] int NOT NULL,
                    [Purpose] int NOT NULL,
                    [Status] int NOT NULL,
                    [Provider] int NOT NULL,
                    [ProviderTxnId] nvarchar(120) NULL,
                    [ReceiptImagePath] nvarchar(500) NULL,
                    [PayerNote] nvarchar(500) NULL,
                    [IdempotencyKey] nvarchar(64) NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [ExpiresAt] datetime2 NOT NULL,
                    [CreatedByUserId] nvarchar(450) NOT NULL,
                    [ProofSubmittedAt] datetime2 NULL,
                    [SettledAt] datetime2 NULL,
                    [ProcessedByUserId] nvarchar(450) NULL,
                    [AdminNotes] nvarchar(500) NULL,
                    [AllocatedToSubscription] decimal(18,2) NOT NULL CONSTRAINT [DF_ClientPaymentIntents_AllocatedToSubscription] DEFAULT (0),
                    [AllocatedToWallet] decimal(18,2) NOT NULL CONSTRAINT [DF_ClientPaymentIntents_AllocatedToWallet] DEFAULT (0),
                    [CyclesApplied] int NOT NULL CONSTRAINT [DF_ClientPaymentIntents_CyclesApplied] DEFAULT (0),
                    [NewExpirationDate] datetime2 NULL,
                    [ConfirmedAmount] decimal(18,2) NULL,
                    CONSTRAINT [PK_ClientPaymentIntents] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ClientPaymentIntents_Clients_ClientId]
                        FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id]) ON DELETE NO ACTION,
                    CONSTRAINT [FK_ClientPaymentIntents_Networks_NetworkId]
                        FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                    CONSTRAINT [FK_ClientPaymentIntents_CollectionPointAccounts_TargetCollectionPointAccountId]
                        FOREIGN KEY ([TargetCollectionPointAccountId]) REFERENCES [dbo].[CollectionPointAccounts] ([Id]) ON DELETE NO ACTION,
                    CONSTRAINT [FK_ClientPaymentIntents_AspNetUsers_CreatedByUserId]
                        FOREIGN KEY ([CreatedByUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE NO ACTION,
                    CONSTRAINT [FK_ClientPaymentIntents_AspNetUsers_ProcessedByUserId]
                        FOREIGN KEY ([ProcessedByUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE SET NULL
                );

                CREATE UNIQUE INDEX [IX_ClientPaymentIntents_PublicCode]
                    ON [dbo].[ClientPaymentIntents] ([PublicCode]);
                CREATE UNIQUE INDEX [IX_ClientPaymentIntents_IdempotencyKey]
                    ON [dbo].[ClientPaymentIntents] ([IdempotencyKey]);
                CREATE UNIQUE INDEX [IX_ClientPaymentIntents_ProviderTxnId]
                    ON [dbo].[ClientPaymentIntents] ([ProviderTxnId])
                    WHERE [ProviderTxnId] IS NOT NULL;
                CREATE INDEX [IX_ClientPaymentIntents_ClientId]
                    ON [dbo].[ClientPaymentIntents] ([ClientId]);
                CREATE INDEX [IX_ClientPaymentIntents_NetworkId]
                    ON [dbo].[ClientPaymentIntents] ([NetworkId]);
                CREATE INDEX [IX_ClientPaymentIntents_Status]
                    ON [dbo].[ClientPaymentIntents] ([Status]);
                CREATE INDEX [IX_ClientPaymentIntents_CreatedAt]
                    ON [dbo].[ClientPaymentIntents] ([CreatedAt]);
                CREATE INDEX [IX_ClientPaymentIntents_TargetCollectionPointAccountId]
                    ON [dbo].[ClientPaymentIntents] ([TargetCollectionPointAccountId]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ClientPaymentIntents', N'U') IS NOT NULL
            BEGIN
                DROP TABLE [dbo].[ClientPaymentIntents];
            END

            IF COL_LENGTH(N'dbo.CompanySettings', N'SmartIntentTtlMinutes') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CompanySettings] DROP CONSTRAINT [DF_CompanySettings_SmartIntentTtlMinutes];
                ALTER TABLE [dbo].[CompanySettings] DROP COLUMN [SmartIntentTtlMinutes];
            END

            IF COL_LENGTH(N'dbo.CompanySettings', N'SmartPayAllocationPolicy') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CompanySettings] DROP CONSTRAINT [DF_CompanySettings_SmartPayAllocationPolicy];
                ALTER TABLE [dbo].[CompanySettings] DROP COLUMN [SmartPayAllocationPolicy];
            END

            IF COL_LENGTH(N'dbo.CompanySettings', N'SmartPayEnabled') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CompanySettings] DROP CONSTRAINT [DF_CompanySettings_SmartPayEnabled];
                ALTER TABLE [dbo].[CompanySettings] DROP COLUMN [SmartPayEnabled];
            END
            """);
    }
}
