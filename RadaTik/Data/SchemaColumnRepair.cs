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

        await EnsureColumnAsync(db, "AspNetUsers", "EmployeeDepartment", """
            ALTER TABLE [dbo].[AspNetUsers] ADD [EmployeeDepartment] int NOT NULL
                CONSTRAINT [DF_AspNetUsers_EmployeeDepartment] DEFAULT (0);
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
