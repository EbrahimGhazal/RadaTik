using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace RadaTik.Data;

/// <summary>
/// إصلاح أعمدة نُسجّلت في Model/Snapshot لكن لم تُطبَّق فعلياً (هجرات فارغة أو قاعدة قديمة).
/// </summary>
public static class SchemaColumnRepair
{
    public static async Task EnsurePendingColumnsAsync(ApplicationDbContext db, ILogger? logger = null, CancellationToken ct = default)
    {
        await EnsureColumnAsync(db, "JoinRequests", "NetworkId", """
            ALTER TABLE [dbo].[JoinRequests] ADD [NetworkId] int NULL;
            """, logger, ct);

        await db.Database.ExecuteSqlRawAsync("""
            UPDATE jr
            SET jr.NetworkId = p.NetworkId
            FROM [dbo].[JoinRequests] jr
            INNER JOIN [dbo].[Profiles] p ON p.Id = jr.RequestedProfileId
            WHERE jr.NetworkId IS NULL AND p.NetworkId IS NOT NULL;

            IF (SELECT COUNT(1) FROM [dbo].[Networks] WHERE [ParentNetworkId] IS NULL) = 1
            BEGIN
                UPDATE [dbo].[JoinRequests]
                SET [NetworkId] = (SELECT TOP (1) [Id] FROM [dbo].[Networks] WHERE [ParentNetworkId] IS NULL)
                WHERE [NetworkId] IS NULL AND [RequestType] IN (1, 2);
            END
            """, ct);

        await EnsureColumnAsync(db, "AspNetUsers", "EmployeeDepartment", """
            ALTER TABLE [dbo].[AspNetUsers] ADD [EmployeeDepartment] int NOT NULL
                CONSTRAINT [DF_AspNetUsers_EmployeeDepartment] DEFAULT (0);
            """, logger, ct);

        await EnsureColumnAsync(db, "PaymentTransactions", "CommissionAmount", """
            ALTER TABLE [dbo].[PaymentTransactions] ADD [CommissionAmount] decimal(18,2) NOT NULL
                CONSTRAINT [DF_PaymentTransactions_CommissionAmount] DEFAULT (0);
            """, logger, ct);

        await EnsureColumnAsync(db, "FeaturePublicInfos", "RenewalPolicyHtml", """
            ALTER TABLE [dbo].[FeaturePublicInfos] ADD [RenewalPolicyHtml] nvarchar(max) NULL;
            """, logger, ct);

        await EnsureColumnAsync(db, "Clients", "IsVip", """
            ALTER TABLE [dbo].[Clients] ADD [IsVip] bit NOT NULL
                CONSTRAINT [DF_Clients_IsVip] DEFAULT (0);
            """, logger, ct);
        await EnsureColumnAsync(db, "Clients", "VipNote", """
            ALTER TABLE [dbo].[Clients] ADD [VipNote] nvarchar(200) NULL;
            """, logger, ct);
        await EnsureColumnAsync(db, "Clients", "VipSince", """
            ALTER TABLE [dbo].[Clients] ADD [VipSince] datetime2 NULL;
            """, logger, ct);
        await EnsureColumnAsync(db, "Clients", "Occupation", """
            ALTER TABLE [dbo].[Clients] ADD [Occupation] nvarchar(100) NULL;
            """, logger, ct);
        await EnsureColumnAsync(db, "Clients", "Workplace", """
            ALTER TABLE [dbo].[Clients] ADD [Workplace] nvarchar(200) NULL;
            """, logger, ct);
        await EnsureColumnAsync(db, "Clients", "NationalIdFrontPath", """
            ALTER TABLE [dbo].[Clients] ADD [NationalIdFrontPath] nvarchar(260) NULL;
            """, logger, ct);
        await EnsureColumnAsync(db, "Clients", "NationalIdBackPath", """
            ALTER TABLE [dbo].[Clients] ADD [NationalIdBackPath] nvarchar(260) NULL;
            """, logger, ct);
        await EnsureColumnAsync(db, "Clients", "VipBenefitKind", """
            ALTER TABLE [dbo].[Clients] ADD [VipBenefitKind] int NOT NULL
                CONSTRAINT [DF_Clients_VipBenefitKind] DEFAULT (0);
            """, logger, ct);
        await EnsureColumnAsync(db, "Clients", "VipDiscountPercent", """
            ALTER TABLE [dbo].[Clients] ADD [VipDiscountPercent] decimal(5,2) NOT NULL
                CONSTRAINT [DF_Clients_VipDiscountPercent] DEFAULT (0);
            """, logger, ct);

        await EnsureColumnAsync(db, "Networks", "VipDiscountPercent", """
            ALTER TABLE [dbo].[Networks] ADD [VipDiscountPercent] decimal(5,2) NOT NULL
                CONSTRAINT [DF_Networks_VipDiscountPercent] DEFAULT (0);
            """, logger, ct);
        await EnsureColumnAsync(db, "Networks", "VipGraceDays", """
            ALTER TABLE [dbo].[Networks] ADD [VipGraceDays] int NOT NULL
                CONSTRAINT [DF_Networks_VipGraceDays] DEFAULT (0);
            """, logger, ct);
        await EnsureColumnAsync(db, "Networks", "VipSkipAutoDisable", """
            ALTER TABLE [dbo].[Networks] ADD [VipSkipAutoDisable] bit NOT NULL
                CONSTRAINT [DF_Networks_VipSkipAutoDisable] DEFAULT (0);
            """, logger, ct);
        await EnsureColumnAsync(db, "Networks", "SubscriptionCutoffMinutes", """
            ALTER TABLE [dbo].[Networks] ADD [SubscriptionCutoffMinutes] int NOT NULL
                CONSTRAINT [DF_Networks_SubscriptionCutoffMinutes] DEFAULT (1439);
            """, logger, ct);

        await EnsureColumnAsync(db, "PasswordResetRequests", "TargetAudience", """
            ALTER TABLE [dbo].[PasswordResetRequests] ADD [TargetAudience] int NOT NULL
                CONSTRAINT [DF_PasswordResetRequests_TargetAudience] DEFAULT (0);
            """, logger, ct);

        await EnsureTableAsync(db, "MikroTikProgramProjects", """
            CREATE TABLE [dbo].[MikroTikProgramProjects] (
                [Id] int NOT NULL IDENTITY(1,1),
                [NetworkId] int NOT NULL,
                [Title] nvarchar(200) NOT NULL,
                [ScenarioKey] nvarchar(40) NOT NULL,
                [TargetMode] tinyint NOT NULL,
                [WorkMode] tinyint NOT NULL,
                [BoardModel] nvarchar(120) NOT NULL,
                [RouterOsMajor] tinyint NOT NULL,
                [IntentJson] nvarchar(max) NOT NULL,
                [ScriptBody] nvarchar(max) NOT NULL,
                [Instructions] nvarchar(max) NOT NULL,
                [Warnings] nvarchar(max) NULL,
                [RiskFlagsJson] nvarchar(max) NOT NULL,
                [Status] tinyint NOT NULL,
                [CreatedByUserId] nvarchar(450) NULL,
                [CreatedAtUtc] datetime2 NOT NULL,
                [UpdatedAtUtc] datetime2 NOT NULL,
                CONSTRAINT [PK_MikroTikProgramProjects] PRIMARY KEY ([Id])
            );
            CREATE INDEX [IX_MikroTikProgramProjects_NetworkId_UpdatedAtUtc]
                ON [dbo].[MikroTikProgramProjects] ([NetworkId], [UpdatedAtUtc]);
            CREATE INDEX [IX_MikroTikProgramProjects_NetworkId_ScenarioKey]
                ON [dbo].[MikroTikProgramProjects] ([NetworkId], [ScenarioKey]);
            """, logger, ct);

        await EnsureTableAsync(db, "MikroTikSyncOutbox", """
            CREATE TABLE [dbo].[MikroTikSyncOutbox] (
                [Id] bigint NOT NULL IDENTITY(1,1),
                [EntityType] nvarchar(32) NOT NULL,
                [EntityId] int NOT NULL,
                [Action] int NOT NULL,
                [ServerId] int NULL,
                [UserName] nvarchar(128) NULL,
                [ProfileName] nvarchar(128) NULL,
                [Status] int NOT NULL CONSTRAINT [DF_MikroTikSyncOutbox_Status] DEFAULT (0),
                [AttemptCount] int NOT NULL CONSTRAINT [DF_MikroTikSyncOutbox_AttemptCount] DEFAULT (0),
                [CreatedAtUtc] datetime2 NOT NULL,
                [AvailableAtUtc] datetime2 NOT NULL,
                [LockedUntilUtc] datetime2 NULL,
                [CompletedAtUtc] datetime2 NULL,
                [LastError] nvarchar(1000) NULL,
                CONSTRAINT [PK_MikroTikSyncOutbox] PRIMARY KEY ([Id])
            );
            CREATE INDEX [IX_MikroTikSyncOutbox_Status_AvailableAtUtc_Id]
                ON [dbo].[MikroTikSyncOutbox] ([Status], [AvailableAtUtc], [Id]);
            CREATE INDEX [IX_MikroTikSyncOutbox_EntityType_EntityId]
                ON [dbo].[MikroTikSyncOutbox] ([EntityType], [EntityId]);
            """, logger, ct);

        await EnsureTableAsync(db, "IpamSubnets", """
            CREATE TABLE [dbo].[IpamSubnets] (
                [Id] int NOT NULL IDENTITY(1,1),
                [NetworkId] int NOT NULL,
                [Name] nvarchar(80) NOT NULL,
                [Cidr] nvarchar(32) NOT NULL,
                [Gateway] nvarchar(45) NULL,
                [Vlan] int NULL,
                [Notes] nvarchar(400) NULL,
                [CreatedAtUtc] datetime2 NOT NULL,
                CONSTRAINT [PK_IpamSubnets] PRIMARY KEY ([Id])
            );
            CREATE UNIQUE INDEX [IX_IpamSubnets_NetworkId_Cidr]
                ON [dbo].[IpamSubnets] ([NetworkId], [Cidr]);
            """, logger, ct);

        await EnsureTableAsync(db, "IpamAllocations", """
            CREATE TABLE [dbo].[IpamAllocations] (
                [Id] int NOT NULL IDENTITY(1,1),
                [NetworkId] int NOT NULL,
                [SubnetId] int NOT NULL,
                [Address] nvarchar(45) NOT NULL,
                [ClientId] int NULL,
                [Label] nvarchar(120) NOT NULL,
                [Notes] nvarchar(400) NULL,
                [CreatedAtUtc] datetime2 NOT NULL,
                CONSTRAINT [PK_IpamAllocations] PRIMARY KEY ([Id])
            );
            CREATE UNIQUE INDEX [IX_IpamAllocations_SubnetId_Address]
                ON [dbo].[IpamAllocations] ([SubnetId], [Address]);
            CREATE INDEX [IX_IpamAllocations_NetworkId]
                ON [dbo].[IpamAllocations] ([NetworkId]);
            """, logger, ct);

        await EnsureTableAsync(db, "RadiusEndpoints", """
            CREATE TABLE [dbo].[RadiusEndpoints] (
                [Id] int NOT NULL IDENTITY(1,1),
                [NetworkId] int NOT NULL,
                [Name] nvarchar(80) NOT NULL,
                [Host] nvarchar(200) NOT NULL,
                [AuthPort] int NOT NULL CONSTRAINT [DF_RadiusEndpoints_AuthPort] DEFAULT (1812),
                [AccountingPort] int NOT NULL CONSTRAINT [DF_RadiusEndpoints_AccountingPort] DEFAULT (1813),
                [SecretProtected] nvarchar(800) NULL,
                [Notes] nvarchar(400) NULL,
                [CreatedAtUtc] datetime2 NOT NULL,
                CONSTRAINT [PK_RadiusEndpoints] PRIMARY KEY ([Id])
            );
            CREATE INDEX [IX_RadiusEndpoints_NetworkId]
                ON [dbo].[RadiusEndpoints] ([NetworkId]);
            """, logger, ct);

        await EnsureTableAsync(db, "NativePushDevices", """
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
            """, logger, ct);

        await EnsureTableAsync(db, "PublicSiteCounters", """
            CREATE TABLE [dbo].[PublicSiteCounters] (
                [Key] nvarchar(64) NOT NULL,
                [Count] bigint NOT NULL CONSTRAINT [DF_PublicSiteCounters_Count] DEFAULT (0),
                [UpdatedUtc] datetime2 NOT NULL CONSTRAINT [DF_PublicSiteCounters_UpdatedUtc] DEFAULT (SYSUTCDATETIME()),
                CONSTRAINT [PK_PublicSiteCounters] PRIMARY KEY ([Key])
            );
            """, logger, ct);

        await EnsureTableAsync(db, "CompanySocialLinks", """
            CREATE TABLE [dbo].[CompanySocialLinks] (
                [Id] int NOT NULL IDENTITY(1,1),
                [CompanyNetworkId] int NOT NULL,
                [Platform] int NOT NULL,
                [DisplayName] nvarchar(80) NOT NULL,
                [Url] nvarchar(500) NOT NULL,
                [IsVisibleToClients] bit NOT NULL CONSTRAINT [DF_CompanySocialLinks_IsVisibleToClients] DEFAULT (1),
                [SortOrder] int NOT NULL CONSTRAINT [DF_CompanySocialLinks_SortOrder] DEFAULT (0),
                [UpdatedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_CompanySocialLinks_UpdatedAtUtc] DEFAULT (SYSUTCDATETIME()),
                CONSTRAINT [PK_CompanySocialLinks] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_CompanySocialLinks_Networks_CompanyNetworkId]
                    FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE
            );
            CREATE INDEX [IX_CompanySocialLinks_CompanyNetworkId_SortOrder]
                ON [dbo].[CompanySocialLinks] ([CompanyNetworkId], [SortOrder]);
            """, logger, ct);

        await EnsureTableAsync(db, "CompanyComplaintContacts", """
            CREATE TABLE [dbo].[CompanyComplaintContacts] (
                [Id] int NOT NULL IDENTITY(1,1),
                [CompanyNetworkId] int NOT NULL,
                [Label] nvarchar(80) NOT NULL,
                [PhoneNumber] nvarchar(40) NOT NULL,
                [IsVisibleToClients] bit NOT NULL CONSTRAINT [DF_CompanyComplaintContacts_IsVisibleToClients] DEFAULT (1),
                [SortOrder] int NOT NULL CONSTRAINT [DF_CompanyComplaintContacts_SortOrder] DEFAULT (0),
                [UpdatedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_CompanyComplaintContacts_UpdatedAtUtc] DEFAULT (SYSUTCDATETIME()),
                CONSTRAINT [PK_CompanyComplaintContacts] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_CompanyComplaintContacts_Networks_CompanyNetworkId]
                    FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE
            );
            CREATE INDEX [IX_CompanyComplaintContacts_CompanyNetworkId_SortOrder]
                ON [dbo].[CompanyComplaintContacts] ([CompanyNetworkId], [SortOrder]);
            """, logger, ct);

        await EnsureTableAsync(db, "WarehouseItemImages", """
            CREATE TABLE [dbo].[WarehouseItemImages] (
                [Id] int NOT NULL IDENTITY,
                [CompanyNetworkId] int NOT NULL,
                [WarehouseItemId] int NOT NULL,
                [PublicPath] nvarchar(260) NOT NULL,
                [OriginalFileName] nvarchar(180) NULL,
                [SortOrder] int NOT NULL,
                [CreatedByUserId] nvarchar(450) NULL,
                [CreatedAt] datetime2 NOT NULL,
                CONSTRAINT [PK_WarehouseItemImages] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_WarehouseItemImages_Networks_CompanyNetworkId]
                    FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_WarehouseItemImages_WarehouseItems_WarehouseItemId]
                    FOREIGN KEY ([WarehouseItemId]) REFERENCES [dbo].[WarehouseItems] ([Id]) ON DELETE CASCADE,
                CONSTRAINT [FK_WarehouseItemImages_AspNetUsers_CreatedByUserId]
                    FOREIGN KEY ([CreatedByUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE SET NULL
            );
            CREATE INDEX [IX_WarehouseItemImages_CompanyNetworkId]
                ON [dbo].[WarehouseItemImages] ([CompanyNetworkId]);
            CREATE INDEX [IX_WarehouseItemImages_WarehouseItemId]
                ON [dbo].[WarehouseItemImages] ([WarehouseItemId]);
            CREATE INDEX [IX_WarehouseItemImages_CreatedByUserId]
                ON [dbo].[WarehouseItemImages] ([CreatedByUserId]);
            """, logger, ct);

        await EnsureColumnAsync(db, "MaterialSalesInvoiceLines", "UnitCost", """
            ALTER TABLE [dbo].[MaterialSalesInvoiceLines] ADD [UnitCost] decimal(18,2) NOT NULL
                CONSTRAINT [DF_MaterialSalesInvoiceLines_UnitCost] DEFAULT (0);
            """, logger, ct);

        await EnsureTableAsync(db, "AccountingPeriodCloses", """
            CREATE TABLE [dbo].[AccountingPeriodCloses] (
                [Id] int NOT NULL IDENTITY,
                [CompanyNetworkId] int NOT NULL,
                [Year] int NOT NULL,
                [Month] int NOT NULL,
                [ClosedAtUtc] datetime2 NOT NULL,
                [ClosedByUserId] nvarchar(450) NULL,
                [Notes] nvarchar(250) NULL,
                CONSTRAINT [PK_AccountingPeriodCloses] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_AccountingPeriodCloses_Networks_CompanyNetworkId]
                    FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_AccountingPeriodCloses_AspNetUsers_ClosedByUserId]
                    FOREIGN KEY ([ClosedByUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE NO ACTION
            );
            CREATE UNIQUE INDEX [IX_AccountingPeriodCloses_CompanyNetworkId_Year_Month]
                ON [dbo].[AccountingPeriodCloses] ([CompanyNetworkId], [Year], [Month]);
            CREATE INDEX [IX_AccountingPeriodCloses_ClosedByUserId]
                ON [dbo].[AccountingPeriodCloses] ([ClosedByUserId]);
            """, logger, ct);

        await EnsureTableAsync(db, "CompanySettings", """
            CREATE TABLE [dbo].[CompanySettings] (
                [Id] int NOT NULL IDENTITY,
                [CompanyNetworkId] int NOT NULL,
                [OwnershipType] int NOT NULL,
                [SetupCompleted] bit NOT NULL CONSTRAINT [DF_CompanySettings_SetupCompleted] DEFAULT (0),
                [SetupCompletedAtUtc] datetime2 NULL,
                [DistributionFeePercent] decimal(9,4) NOT NULL CONSTRAINT [DF_CompanySettings_DistributionFeePercent] DEFAULT (0),
                [LaunchWizardSkippedSteps] nvarchar(250) NULL,
                [CreatedAtUtc] datetime2 NOT NULL,
                [UpdatedAtUtc] datetime2 NOT NULL,
                [UpdatedByUserId] nvarchar(450) NULL,
                CONSTRAINT [PK_CompanySettings] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_CompanySettings_Networks_CompanyNetworkId]
                    FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_CompanySettings_AspNetUsers_UpdatedByUserId]
                    FOREIGN KEY ([UpdatedByUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE NO ACTION
            );
            CREATE UNIQUE INDEX [IX_CompanySettings_CompanyNetworkId] ON [dbo].[CompanySettings] ([CompanyNetworkId]);
            """, logger, ct);

        await EnsureColumnAsync(db, "CompanySettings", "LaunchWizardSkippedSteps", """
            ALTER TABLE [dbo].[CompanySettings] ADD [LaunchWizardSkippedSteps] nvarchar(250) NULL;
            """, logger, ct);

        await EnsureColumnAsync(db, "CompanySettings", "SmartPayEnabled", """
            ALTER TABLE [dbo].[CompanySettings] ADD [SmartPayEnabled] bit NOT NULL
                CONSTRAINT [DF_CompanySettings_SmartPayEnabled] DEFAULT (0);
            """, logger, ct);

        await EnsureColumnAsync(db, "CompanySettings", "SmartPayAllocationPolicy", """
            ALTER TABLE [dbo].[CompanySettings] ADD [SmartPayAllocationPolicy] int NOT NULL
                CONSTRAINT [DF_CompanySettings_SmartPayAllocationPolicy] DEFAULT (1);
            """, logger, ct);

        await EnsureColumnAsync(db, "CompanySettings", "SmartIntentTtlMinutes", """
            ALTER TABLE [dbo].[CompanySettings] ADD [SmartIntentTtlMinutes] int NOT NULL
                CONSTRAINT [DF_CompanySettings_SmartIntentTtlMinutes] DEFAULT (60);
            """, logger, ct);

        await EnsureColumnAsync(db, "CompanySettings", "OverdueRenewalPolicy", """
            ALTER TABLE [dbo].[CompanySettings] ADD [OverdueRenewalPolicy] int NOT NULL
                CONSTRAINT [DF_CompanySettings_OverdueRenewalPolicy] DEFAULT (2);
            """, logger, ct);

        await EnsureColumnAsync(db, "CompanySettings", "UnifiedSubscriptionEndDayEnabled", """
            ALTER TABLE [dbo].[CompanySettings] ADD [UnifiedSubscriptionEndDayEnabled] bit NOT NULL
                CONSTRAINT [DF_CompanySettings_UnifiedSubscriptionEndDayEnabled] DEFAULT (0);
            """, logger, ct);

        await EnsureColumnAsync(db, "CompanySettings", "UnifiedSubscriptionEndDay", """
            ALTER TABLE [dbo].[CompanySettings] ADD [UnifiedSubscriptionEndDay] int NULL;
            """, logger, ct);

        await EnsureColumnAsync(db, "CompanySettings", "UnifiedSubscriptionEndHour", """
            ALTER TABLE [dbo].[CompanySettings] ADD [UnifiedSubscriptionEndHour] int NULL;
            """, logger, ct);

        await EnsureColumnAsync(db, "CompanySettings", "UnifiedSubscriptionEndMinute", """
            ALTER TABLE [dbo].[CompanySettings] ADD [UnifiedSubscriptionEndMinute] int NULL;
            """, logger, ct);

        await EnsureTableAsync(db, "ClientPaymentIntents", """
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
            CREATE INDEX [IX_ClientPaymentIntents_PublicCode]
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
            """, logger, ct);

        // الكود الثابت (شركة+جوال) يتكرر — أزل الفرادة القديمة إن وُجدت.
        await db.Database.ExecuteSqlRawAsync(
            """
            IF EXISTS (
                SELECT 1
                FROM sys.indexes
                WHERE name = N'IX_ClientPaymentIntents_PublicCode'
                  AND object_id = OBJECT_ID(N'dbo.ClientPaymentIntents')
                  AND is_unique = 1)
            BEGIN
                DROP INDEX [IX_ClientPaymentIntents_PublicCode] ON [dbo].[ClientPaymentIntents];
                CREATE INDEX [IX_ClientPaymentIntents_PublicCode]
                    ON [dbo].[ClientPaymentIntents] ([PublicCode]);
            END
            """,
            ct);

        await EnsureTableAsync(db, "CompanyPartners", """
            CREATE TABLE [dbo].[CompanyPartners] (
                [Id] int NOT NULL IDENTITY,
                [CompanyNetworkId] int NOT NULL,
                [UserId] nvarchar(450) NOT NULL,
                [DisplayName] nvarchar(150) NOT NULL,
                [SharePercent] decimal(9,4) NOT NULL,
                [IsActive] bit NOT NULL CONSTRAINT [DF_CompanyPartners_IsActive] DEFAULT (1),
                [IsFounder] bit NOT NULL CONSTRAINT [DF_CompanyPartners_IsFounder] DEFAULT (0),
                [CreatedAtUtc] datetime2 NOT NULL,
                CONSTRAINT [PK_CompanyPartners] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_CompanyPartners_Networks_CompanyNetworkId]
                    FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_CompanyPartners_AspNetUsers_UserId]
                    FOREIGN KEY ([UserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE NO ACTION
            );
            CREATE UNIQUE INDEX [IX_CompanyPartners_CompanyNetworkId_UserId]
                ON [dbo].[CompanyPartners] ([CompanyNetworkId], [UserId]);
            """, logger, ct);

        await EnsureTableAsync(db, "CompanyZakatPolicies", """
            CREATE TABLE [dbo].[CompanyZakatPolicies] (
                [Id] int NOT NULL IDENTITY,
                [CompanyNetworkId] int NOT NULL,
                [Enabled] bit NOT NULL CONSTRAINT [DF_CompanyZakatPolicies_Enabled] DEFAULT (0),
                [EnabledSyp] bit NOT NULL CONSTRAINT [DF_CompanyZakatPolicies_EnabledSyp] DEFAULT (0),
                [EnabledUsd] bit NOT NULL CONSTRAINT [DF_CompanyZakatPolicies_EnabledUsd] DEFAULT (0),
                [Basis] int NOT NULL,
                [AmountOrRate] decimal(18,4) NOT NULL CONSTRAINT [DF_CompanyZakatPolicies_AmountOrRate] DEFAULT (0),
                [AmountOrRateSyp] decimal(18,4) NOT NULL CONSTRAINT [DF_CompanyZakatPolicies_AmountOrRateSyp] DEFAULT (0),
                [AmountOrRateUsd] decimal(18,4) NOT NULL CONSTRAINT [DF_CompanyZakatPolicies_AmountOrRateUsd] DEFAULT (0),
                [Frequency] int NOT NULL,
                [Currency] int NOT NULL CONSTRAINT [DF_CompanyZakatPolicies_Currency] DEFAULT (0),
                [UpdatedAtUtc] datetime2 NOT NULL,
                CONSTRAINT [PK_CompanyZakatPolicies] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_CompanyZakatPolicies_Networks_CompanyNetworkId]
                    FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION
            );
            CREATE UNIQUE INDEX [IX_CompanyZakatPolicies_CompanyNetworkId]
                ON [dbo].[CompanyZakatPolicies] ([CompanyNetworkId]);
            """, logger, ct);

        await EnsureColumnAsync(db, "CompanyZakatPolicies", "EnabledSyp", """
            ALTER TABLE [dbo].[CompanyZakatPolicies] ADD [EnabledSyp] bit NOT NULL
                CONSTRAINT [DF_CompanyZakatPolicies_EnabledSyp] DEFAULT (0);
            """, logger, ct);
        await EnsureColumnAsync(db, "CompanyZakatPolicies", "EnabledUsd", """
            ALTER TABLE [dbo].[CompanyZakatPolicies] ADD [EnabledUsd] bit NOT NULL
                CONSTRAINT [DF_CompanyZakatPolicies_EnabledUsd] DEFAULT (0);
            """, logger, ct);
        await EnsureColumnAsync(db, "CompanyZakatPolicies", "AmountOrRateSyp", """
            ALTER TABLE [dbo].[CompanyZakatPolicies] ADD [AmountOrRateSyp] decimal(18,4) NOT NULL
                CONSTRAINT [DF_CompanyZakatPolicies_AmountOrRateSyp] DEFAULT (0);
            """, logger, ct);
        await EnsureColumnAsync(db, "CompanyZakatPolicies", "AmountOrRateUsd", """
            ALTER TABLE [dbo].[CompanyZakatPolicies] ADD [AmountOrRateUsd] decimal(18,4) NOT NULL
                CONSTRAINT [DF_CompanyZakatPolicies_AmountOrRateUsd] DEFAULT (0);
            """, logger, ct);

        await EnsureTableAsync(db, "CompanySettingsChangeRequests", """
            CREATE TABLE [dbo].[CompanySettingsChangeRequests] (
                [Id] int NOT NULL IDENTITY,
                [CompanyNetworkId] int NOT NULL,
                [RequestedByUserId] nvarchar(450) NOT NULL,
                [Status] int NOT NULL,
                [IsInitialSetup] bit NOT NULL CONSTRAINT [DF_CompanySettingsChangeRequests_IsInitialSetup] DEFAULT (0),
                [PayloadJson] nvarchar(max) NOT NULL,
                [Summary] nvarchar(500) NULL,
                [CreatedAtUtc] datetime2 NOT NULL,
                [ResolvedAtUtc] datetime2 NULL,
                CONSTRAINT [PK_CompanySettingsChangeRequests] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_CompanySettingsChangeRequests_Networks_CompanyNetworkId]
                    FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_CompanySettingsChangeRequests_AspNetUsers_RequestedByUserId]
                    FOREIGN KEY ([RequestedByUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE NO ACTION
            );
            CREATE INDEX [IX_CompanySettingsChangeRequests_CompanyNetworkId_Status]
                ON [dbo].[CompanySettingsChangeRequests] ([CompanyNetworkId], [Status]);
            """, logger, ct);

        await EnsureTableAsync(db, "CompanySettingsChangeApprovals", """
            CREATE TABLE [dbo].[CompanySettingsChangeApprovals] (
                [Id] int NOT NULL IDENTITY,
                [ChangeRequestId] int NOT NULL,
                [CompanyNetworkId] int NOT NULL,
                [PartnerUserId] nvarchar(450) NOT NULL,
                [Decision] int NOT NULL,
                [DecidedAtUtc] datetime2 NULL,
                [Note] nvarchar(500) NULL,
                CONSTRAINT [PK_CompanySettingsChangeApprovals] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_CompanySettingsChangeApprovals_ChangeRequests]
                    FOREIGN KEY ([ChangeRequestId]) REFERENCES [dbo].[CompanySettingsChangeRequests] ([Id]) ON DELETE CASCADE,
                CONSTRAINT [FK_CompanySettingsChangeApprovals_Networks_CompanyNetworkId]
                    FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                CONSTRAINT [FK_CompanySettingsChangeApprovals_AspNetUsers_PartnerUserId]
                    FOREIGN KEY ([PartnerUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE NO ACTION
            );
            CREATE UNIQUE INDEX [IX_CompanySettingsChangeApprovals_ChangeRequestId_PartnerUserId]
                ON [dbo].[CompanySettingsChangeApprovals] ([ChangeRequestId], [PartnerUserId]);
            """, logger, ct);

        await EnsureColumnAsync(db, "MoneyDiaryEntries", "IsVoided", """
            ALTER TABLE [dbo].[MoneyDiaryEntries] ADD [IsVoided] bit NOT NULL
                CONSTRAINT [DF_MoneyDiaryEntries_IsVoided] DEFAULT (0);
            """, logger, ct);
        await EnsureColumnAsync(db, "MoneyDiaryEntries", "VoidedAtUtc", """
            ALTER TABLE [dbo].[MoneyDiaryEntries] ADD [VoidedAtUtc] datetime2 NULL;
            """, logger, ct);
        await EnsureColumnAsync(db, "MoneyDiaryEntries", "VoidedByUserId", """
            ALTER TABLE [dbo].[MoneyDiaryEntries] ADD [VoidedByUserId] nvarchar(450) NULL;
            """, logger, ct);

        await EnsureRegulatoryAccessTablesAsync(db, logger, ct);
        await EnsureColumnAsync(db, "RegulatoryDisclosurePolicies", "AutoIncludeNewClientsOnServers", """
            ALTER TABLE [dbo].[RegulatoryDisclosurePolicies] ADD [AutoIncludeNewClientsOnServers] bit NOT NULL
                CONSTRAINT [DF_RegulatoryDisclosurePolicies_AutoIncludeNewClientsOnServers] DEFAULT (0);
            """, logger, ct);
        await EnsureColumnAsync(db, "RegulatoryDisclosurePolicies", "ShowSectorLocations", """
            ALTER TABLE [dbo].[RegulatoryDisclosurePolicies] ADD [ShowSectorLocations] bit NOT NULL
                CONSTRAINT [DF_RegulatoryDisclosurePolicies_ShowSectorLocations] DEFAULT (0);
            """, logger, ct);

        await EnsureColumnAsync(db, "NetworkCustomerServiceSettings", "OfflineThresholdValue", """
            ALTER TABLE [dbo].[NetworkCustomerServiceSettings] ADD [OfflineThresholdValue] int NOT NULL
                CONSTRAINT [DF_CsSet_OffVal] DEFAULT (24);
            """, logger, ct);
        await EnsureColumnAsync(db, "NetworkCustomerServiceSettings", "OfflineThresholdUnit", """
            ALTER TABLE [dbo].[NetworkCustomerServiceSettings] ADD [OfflineThresholdUnit] tinyint NOT NULL
                CONSTRAINT [DF_CsSet_OffUnit] DEFAULT (0);
            """, logger, ct);
        await EnsureColumnAsync(db, "NetworkCustomerServiceSettings", "OfflineOutreachStartLocal", """
            ALTER TABLE [dbo].[NetworkCustomerServiceSettings] ADD [OfflineOutreachStartLocal] int NOT NULL
                CONSTRAINT [DF_CsSet_OffStart] DEFAULT (9);
            """, logger, ct);
        await EnsureColumnAsync(db, "NetworkCustomerServiceSettings", "OfflineOutreachEndLocal", """
            ALTER TABLE [dbo].[NetworkCustomerServiceSettings] ADD [OfflineOutreachEndLocal] int NOT NULL
                CONSTRAINT [DF_CsSet_OffEnd] DEFAULT (21);
            """, logger, ct);

        // ترحيل صفوف قديمة مرة واحدة: أيام الانقطاع السابقة → قيمة+وحدة يوم
        // (لا يمس الإعداد الجديد الافتراضي 24 ساعة عندما تكون الأيام المزامَنة = 1)
        try
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                UPDATE [dbo].[NetworkCustomerServiceSettings]
                SET
                    [OfflineThresholdValue] = CASE
                        WHEN [OfflineThresholdDays] < 1 THEN 1
                        WHEN [OfflineThresholdDays] > 720 THEN 720
                        ELSE [OfflineThresholdDays]
                    END,
                    [OfflineThresholdUnit] = 1
                WHERE [OfflineThresholdUnit] = 0
                  AND [OfflineThresholdValue] = 24
                  AND [OfflineThresholdDays] > 1;
                """,
                ct);
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "ترحيل عتبة التوعية الاستباقية تُخطّي.");
        }

        // قوالب العقود HTML تتجاوز بسهولة 2000 حرفاً (محرر TinyMCE)
        await EnsureCustomServiceItemBodyMaxAsync(db, logger, ct);
        await EnsureTwoFactorDefaultOffAsync(db, logger, ct);
    }

    /// <summary>
    /// التحقق بخطوتين يبقى غير مفعّل افتراضياً. يُطفأ مرة واحدة للحسابات التي فُرض عليها سابقاً،
    /// ثم يبقى اختيار صاحب الحساب بعد ذلك.
    /// </summary>
    private static async Task EnsureTwoFactorDefaultOffAsync(
        ApplicationDbContext db,
        ILogger? logger,
        CancellationToken ct)
    {
        await EnsureTableAsync(db, "AppRuntimeFlags", """
            CREATE TABLE [dbo].[AppRuntimeFlags] (
                [FlagName] nvarchar(80) NOT NULL,
                [AppliedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_AppRuntimeFlags_AppliedAtUtc] DEFAULT (SYSUTCDATETIME()),
                CONSTRAINT [PK_AppRuntimeFlags] PRIMARY KEY ([FlagName])
            );
            """, logger, ct);

        int alreadyApplied = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(1) AS [Value]
                FROM [dbo].[AppRuntimeFlags]
                WHERE [FlagName] = N'TwoFactorDefaultOff'
                """)
            .SingleAsync(ct);

        if (alreadyApplied > 0)
        {
            return;
        }

        int disabled = await db.Database.ExecuteSqlRawAsync(
            """
            UPDATE [dbo].[AspNetUsers]
            SET [TwoFactorEnabled] = 0
            WHERE [TwoFactorEnabled] = 1;
            """,
            ct);

        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO [dbo].[AppRuntimeFlags] ([FlagName], [AppliedAtUtc])
            VALUES (N'TwoFactorDefaultOff', SYSUTCDATETIME());
            """,
            ct);

        logger?.LogInformation(
            "التحقق بخطوتين أُعيد إلى غير مفعّل افتراضياً. الحسابات التي كانت مفعّلة: {Count}.",
            disabled);
    }

    private static async Task EnsureRegulatoryAccessTablesAsync(
        ApplicationDbContext db,
        ILogger? logger,
        CancellationToken ct)
    {
        await EnsureTableAsync(db, "RegulatoryDisclosurePolicies", """
            CREATE TABLE [dbo].[RegulatoryDisclosurePolicies] (
                [Id] int NOT NULL IDENTITY(1,1),
                [CompanyNetworkId] int NOT NULL,
                [SectorsScope] int NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_SectorsScope] DEFAULT (0),
                [ServersScope] int NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_ServersScope] DEFAULT (0),
                [ClientsScope] int NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_ClientsScope] DEFAULT (0),
                [EmployeesScope] int NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_EmployeesScope] DEFAULT (0),
                [ShowClientPhone] bit NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_ShowClientPhone] DEFAULT (0),
                [ShowClientAddress] bit NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_ShowClientAddress] DEFAULT (0),
                [ShowClientSid] bit NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_ShowClientSid] DEFAULT (1),
                [ShowSectorLocations] bit NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_ShowSectorLocations] DEFAULT (0),
                [AutoIncludeNewClientsOnServers] bit NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_AutoIncludeNewClientsOnServers] DEFAULT (0),
                [ShowEmployeePhone] bit NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_ShowEmployeePhone] DEFAULT (0),
                [ShowEmployeeEmail] bit NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_ShowEmployeeEmail] DEFAULT (0),
                [UpdatedByUserId] nvarchar(450) NULL,
                [UpdatedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_RegulatoryDisclosurePolicies_UpdatedAtUtc] DEFAULT (SYSUTCDATETIME()),
                CONSTRAINT [PK_RegulatoryDisclosurePolicies] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_RegulatoryDisclosurePolicies_Networks_CompanyNetworkId]
                    FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX [IX_RegulatoryDisclosurePolicies_CompanyNetworkId]
                ON [dbo].[RegulatoryDisclosurePolicies] ([CompanyNetworkId]);
            """, logger, ct);

        await EnsureTableAsync(db, "RegulatoryResourceGrants", """
            CREATE TABLE [dbo].[RegulatoryResourceGrants] (
                [Id] int NOT NULL IDENTITY(1,1),
                [PolicyId] int NOT NULL,
                [ResourceType] int NOT NULL,
                [ResourceKey] nvarchar(64) NOT NULL,
                CONSTRAINT [PK_RegulatoryResourceGrants] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_RegulatoryResourceGrants_Policies_PolicyId]
                    FOREIGN KEY ([PolicyId]) REFERENCES [dbo].[RegulatoryDisclosurePolicies] ([Id]) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX [IX_RegulatoryResourceGrants_Policy_Type_Key]
                ON [dbo].[RegulatoryResourceGrants] ([PolicyId], [ResourceType], [ResourceKey]);
            """, logger, ct);

        await EnsureTableAsync(db, "RegulatoryAccessAccounts", """
            CREATE TABLE [dbo].[RegulatoryAccessAccounts] (
                [Id] int NOT NULL IDENTITY(1,1),
                [CompanyNetworkId] int NOT NULL,
                [UserId] nvarchar(450) NOT NULL,
                [DisplayLabel] nvarchar(120) NOT NULL,
                [IsActive] bit NOT NULL CONSTRAINT [DF_RegulatoryAccessAccounts_IsActive] DEFAULT (1),
                [ExpiresAtUtc] datetime2 NULL,
                [CreatedByUserId] nvarchar(450) NULL,
                [CreatedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_RegulatoryAccessAccounts_CreatedAtUtc] DEFAULT (SYSUTCDATETIME()),
                [UpdatedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_RegulatoryAccessAccounts_UpdatedAtUtc] DEFAULT (SYSUTCDATETIME()),
                [Notes] nvarchar(500) NULL,
                CONSTRAINT [PK_RegulatoryAccessAccounts] PRIMARY KEY ([Id]),
                CONSTRAINT [FK_RegulatoryAccessAccounts_Networks_CompanyNetworkId]
                    FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE,
                CONSTRAINT [FK_RegulatoryAccessAccounts_AspNetUsers_UserId]
                    FOREIGN KEY ([UserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE CASCADE
            );
            CREATE INDEX [IX_RegulatoryAccessAccounts_CompanyNetworkId]
                ON [dbo].[RegulatoryAccessAccounts] ([CompanyNetworkId]);
            CREATE UNIQUE INDEX [IX_RegulatoryAccessAccounts_UserId]
                ON [dbo].[RegulatoryAccessAccounts] ([UserId]);
            """, logger, ct);

        await EnsureTableAsync(db, "RegulatoryAccessAuditLogs", """
            CREATE TABLE [dbo].[RegulatoryAccessAuditLogs] (
                [Id] int NOT NULL IDENTITY(1,1),
                [CompanyNetworkId] int NOT NULL,
                [UserId] nvarchar(450) NULL,
                [UserName] nvarchar(256) NULL,
                [Action] nvarchar(200) NOT NULL,
                [ResourceType] nvarchar(200) NULL,
                [ResourceId] nvarchar(100) NULL,
                [Path] nvarchar(500) NULL,
                [Summary] nvarchar(1000) NULL,
                [CreatedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_RegulatoryAccessAuditLogs_CreatedAtUtc] DEFAULT (SYSUTCDATETIME()),
                CONSTRAINT [PK_RegulatoryAccessAuditLogs] PRIMARY KEY ([Id])
            );
            CREATE INDEX [IX_RegulatoryAccessAuditLogs_CompanyNetworkId]
                ON [dbo].[RegulatoryAccessAuditLogs] ([CompanyNetworkId]);
            CREATE INDEX [IX_RegulatoryAccessAuditLogs_CreatedAtUtc]
                ON [dbo].[RegulatoryAccessAuditLogs] ([CreatedAtUtc]);
            CREATE INDEX [IX_RegulatoryAccessAuditLogs_UserId]
                ON [dbo].[RegulatoryAccessAuditLogs] ([UserId]);
            """, logger, ct);
    }

    private static async Task EnsureCustomServiceItemBodyMaxAsync(
        ApplicationDbContext db,
        ILogger? logger,
        CancellationToken ct)
    {
        int needsWiden = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT CASE
                    WHEN EXISTS (
                        SELECT 1
                        FROM sys.columns c
                        INNER JOIN sys.tables t ON c.object_id = t.object_id
                        INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
                        WHERE s.name = N'dbo'
                          AND t.name = N'CustomServiceItems'
                          AND c.name = N'Body'
                          AND c.system_type_id = 231 /* nvarchar */
                          AND c.max_length <> -1
                    ) THEN 1
                    ELSE 0
                END AS [Value]
                """)
            .SingleAsync(ct);

        if (needsWiden != 1)
        {
            return;
        }

        logger?.LogWarning(
            "إصلاح Schema: توسيع CustomServiceItems.Body إلى nvarchar(max) لدعم قوالب العقود الطويلة.");

        await db.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE [dbo].[CustomServiceItems] ALTER COLUMN [Body] nvarchar(max) NULL;
            """,
            ct);
    }

    private static async Task EnsureColumnAsync(
        ApplicationDbContext db,
        string tableName,
        string columnName,
        string addColumnSql,
        ILogger? logger,
        CancellationToken ct)
    {
        bool exists = await ColumnExistsAsync(db, tableName, columnName, ct);
        if (exists)
        {
            return;
        }

        logger?.LogWarning(
            "إصلاح Schema: إضافة العمود {Column} إلى {Table} لأنه مفقود في قاعدة البيانات.",
            columnName,
            tableName);

        await db.Database.ExecuteSqlRawAsync(addColumnSql, ct);
    }

    private static async Task EnsureTableAsync(
        ApplicationDbContext db,
        string tableName,
        string createTableSql,
        ILogger? logger,
        CancellationToken ct)
    {
        bool exists = await TableExistsAsync(db, tableName, ct);
        if (exists)
        {
            return;
        }

        logger?.LogWarning("إصلاح Schema: إنشاء الجدول {Table} لأنه مفقود في قاعدة البيانات.", tableName);
        await db.Database.ExecuteSqlRawAsync(createTableSql, ct);
    }

    private static async Task<bool> TableExistsAsync(
        ApplicationDbContext db,
        string tableName,
        CancellationToken ct)
    {
        int count = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(1) AS [Value]
                FROM sys.tables t
                INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
                WHERE s.name = N'dbo' AND t.name = {0}
                """,
                tableName)
            .SingleAsync(ct);

        return count > 0;
    }

    private static async Task<bool> ColumnExistsAsync(
        ApplicationDbContext db,
        string tableName,
        string columnName,
        CancellationToken ct)
    {
        int count = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(1) AS [Value]
                FROM sys.columns c
                INNER JOIN sys.tables t ON c.object_id = t.object_id
                INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
                WHERE s.name = N'dbo' AND t.name = {0} AND c.name = {1}
                """,
                tableName,
                columnName)
            .SingleAsync(ct);

        return count > 0;
    }
}
