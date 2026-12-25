using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261104100000_AddMikroTikScriptDraftsAndWidenAllowedActions")]
public partial class AddMikroTikScriptDraftsAndWidenAllowedActions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceAiAgents', N'AllowedActions') IS NOT NULL
            BEGIN
                DECLARE @t nvarchar(128) = (
                    SELECT t.name FROM sys.columns c
                    INNER JOIN sys.types t ON c.user_type_id = t.user_type_id
                    WHERE c.object_id = OBJECT_ID(N'dbo.NetworkCustomerServiceAiAgents')
                      AND c.name = N'AllowedActions');

                -- Drop every default constraint on AllowedActions (by link or known name).
                DECLARE @df sysname;
                DECLARE df_cursor CURSOR LOCAL FAST_FORWARD FOR
                    SELECT dc.name
                    FROM sys.default_constraints dc
                    WHERE dc.parent_object_id = OBJECT_ID(N'dbo.NetworkCustomerServiceAiAgents')
                      AND (
                            dc.name = N'DF_CsAiAg_Actions'
                            OR dc.parent_column_id = (
                                SELECT c.column_id
                                FROM sys.columns c
                                WHERE c.object_id = OBJECT_ID(N'dbo.NetworkCustomerServiceAiAgents')
                                  AND c.name = N'AllowedActions')
                      );
                OPEN df_cursor;
                FETCH NEXT FROM df_cursor INTO @df;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    DECLARE @drop nvarchar(400) =
                        N'ALTER TABLE [dbo].[NetworkCustomerServiceAiAgents] DROP CONSTRAINT [' + @df + N']';
                    EXEC(@drop);
                    FETCH NEXT FROM df_cursor INTO @df;
                END
                CLOSE df_cursor;
                DEALLOCATE df_cursor;

                IF @t IS NOT NULL AND @t <> N'smallint'
                BEGIN
                    ALTER TABLE [dbo].[NetworkCustomerServiceAiAgents]
                        ALTER COLUMN [AllowedActions] smallint NOT NULL;
                END

                IF NOT EXISTS (
                    SELECT 1 FROM sys.default_constraints
                    WHERE parent_object_id = OBJECT_ID(N'dbo.NetworkCustomerServiceAiAgents')
                      AND name = N'DF_CsAiAg_Actions')
                BEGIN
                    ALTER TABLE [dbo].[NetworkCustomerServiceAiAgents]
                        ADD CONSTRAINT [DF_CsAiAg_Actions] DEFAULT ((7)) FOR [AllowedActions];
                END
            END

            IF OBJECT_ID(N'dbo.CustomerServiceMikroTikScriptDrafts', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CustomerServiceMikroTikScriptDrafts] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [NetworkId] int NOT NULL,
                    [ConversationId] int NULL,
                    [CreatedByAiAgentId] int NULL,
                    [ReviewedByAiAgentId] int NULL,
                    [BoardModel] nvarchar(120) NOT NULL,
                    [RouterOsMajor] tinyint NOT NULL CONSTRAINT [DF_CsMtScript_Ros] DEFAULT (7),
                    [RequestTitle] nvarchar(200) NOT NULL,
                    [RequestDetail] nvarchar(max) NOT NULL,
                    [Assumptions] nvarchar(max) NULL,
                    [ScriptBody] nvarchar(max) NOT NULL,
                    [Warnings] nvarchar(max) NULL,
                    [RiskFlagsJson] nvarchar(max) NOT NULL CONSTRAINT [DF_CsMtScript_Risk] DEFAULT (N'[]'),
                    [ReviewNotes] nvarchar(max) NULL,
                    [Status] tinyint NOT NULL CONSTRAINT [DF_CsMtScript_Status] DEFAULT (0),
                    [ManagerAcknowledgedAtUtc] datetime2 NULL,
                    [AcknowledgedByUserId] nvarchar(450) NULL,
                    [CopiedAtUtc] datetime2 NULL,
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [UpdatedAtUtc] datetime2 NOT NULL,
                    [ReviewedAtUtc] datetime2 NULL,
                    CONSTRAINT [PK_CustomerServiceMikroTikScriptDrafts] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsMtScript_Network] FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_CsMtScript_CreatedBy] FOREIGN KEY ([CreatedByAiAgentId]) REFERENCES [dbo].[NetworkCustomerServiceAiAgents] ([Id]),
                    CONSTRAINT [FK_CsMtScript_ReviewedBy] FOREIGN KEY ([ReviewedByAiAgentId]) REFERENCES [dbo].[NetworkCustomerServiceAiAgents] ([Id])
                );
                CREATE INDEX [IX_CsMtScript_Network_Created] ON [dbo].[CustomerServiceMikroTikScriptDrafts] ([NetworkId], [CreatedAtUtc] DESC);
                CREATE INDEX [IX_CsMtScript_Network_Status] ON [dbo].[CustomerServiceMikroTikScriptDrafts] ([NetworkId], [Status], [UpdatedAtUtc] DESC);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceMikroTikScriptDrafts', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerServiceMikroTikScriptDrafts];
            """);
    }
}
