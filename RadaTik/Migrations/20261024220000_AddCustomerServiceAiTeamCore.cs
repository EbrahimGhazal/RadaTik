using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261024220000_AddCustomerServiceAiTeamCore")]
public partial class AddCustomerServiceAiTeamCore : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'AiDraftModeEnabled') IS NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    ADD [AiDraftModeEnabled] bit NOT NULL CONSTRAINT [DF_CsSet_AiDraft] DEFAULT (0),
                        [AiAfterHoursOnlyAutoReply] bit NOT NULL CONSTRAINT [DF_CsSet_AiAfter] DEFAULT (0),
                        [AiBusinessHoursStartLocal] int NOT NULL CONSTRAINT [DF_CsSet_AiBhStart] DEFAULT (9),
                        [AiBusinessHoursEndLocal] int NOT NULL CONSTRAINT [DF_CsSet_AiBhEnd] DEFAULT (17);
            END

            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'ActiveAiAgentId') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations]
                    ADD [ActiveAiAgentId] int NULL,
                        [IntentCategory] tinyint NULL,
                        [Priority] tinyint NOT NULL CONSTRAINT [DF_CsConv_Priority] DEFAULT (0),
                        [HandoffSummary] nvarchar(2000) NULL;
            END

            IF COL_LENGTH(N'dbo.CustomerServiceMessages', N'AiAgentId') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceMessages]
                    ADD [AiAgentId] int NULL;
            END

            IF OBJECT_ID(N'dbo.NetworkCustomerServiceAiAgents', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[NetworkCustomerServiceAiAgents] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [NetworkId] int NOT NULL,
                    [Role] tinyint NOT NULL,
                    [DisplayName] nvarchar(80) NOT NULL,
                    [Gender] tinyint NOT NULL CONSTRAINT [DF_CsAiAg_Gender] DEFAULT (1),
                    [IsEnabled] bit NOT NULL CONSTRAINT [DF_CsAiAg_Enabled] DEFAULT (1),
                    [SystemPromptOverride] nvarchar(2000) NULL,
                    [AllowedActions] tinyint NOT NULL CONSTRAINT [DF_CsAiAg_Actions] DEFAULT (7),
                    [SortOrder] int NOT NULL CONSTRAINT [DF_CsAiAg_Sort] DEFAULT (0),
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [UpdatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_NetworkCustomerServiceAiAgents] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsAiAg_Network] FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX [IX_CsAiAg_Network_Role] ON [dbo].[NetworkCustomerServiceAiAgents] ([NetworkId], [Role]);
            END

            IF OBJECT_ID(N'dbo.NetworkCustomerServiceKnowledgeEntries', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[NetworkCustomerServiceKnowledgeEntries] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [NetworkId] int NOT NULL,
                    [Title] nvarchar(160) NOT NULL,
                    [Body] nvarchar(4000) NOT NULL,
                    [Tags] nvarchar(200) NULL,
                    [IsEnabled] bit NOT NULL CONSTRAINT [DF_CsKnow_Enabled] DEFAULT (1),
                    [SortOrder] int NOT NULL CONSTRAINT [DF_CsKnow_Sort] DEFAULT (0),
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [UpdatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_NetworkCustomerServiceKnowledgeEntries] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsKnow_Network] FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE
                );
                CREATE INDEX [IX_CsKnow_Network] ON [dbo].[NetworkCustomerServiceKnowledgeEntries] ([NetworkId], [IsEnabled]);
            END

            IF OBJECT_ID(N'dbo.CustomerServiceAiMetricsDaily', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CustomerServiceAiMetricsDaily] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [NetworkId] int NOT NULL,
                    [DayUtc] date NOT NULL,
                    [AiReplies] int NOT NULL CONSTRAINT [DF_CsAiMet_Replies] DEFAULT (0),
                    [Handoffs] int NOT NULL CONSTRAINT [DF_CsAiMet_Handoffs] DEFAULT (0),
                    [TicketsCreated] int NOT NULL CONSTRAINT [DF_CsAiMet_Tickets] DEFAULT (0),
                    [DraftsSaved] int NOT NULL CONSTRAINT [DF_CsAiMet_Drafts] DEFAULT (0),
                    [CopilotSuggestions] int NOT NULL CONSTRAINT [DF_CsAiMet_Copilot] DEFAULT (0),
                    CONSTRAINT [PK_CustomerServiceAiMetricsDaily] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsAiMet_Network] FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX [IX_CsAiMet_Network_Day] ON [dbo].[CustomerServiceAiMetricsDaily] ([NetworkId], [DayUtc]);
            END

            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'ActiveAiAgentId') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CsConv_ActiveAiAgent')
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations]
                    ADD CONSTRAINT [FK_CsConv_ActiveAiAgent]
                    FOREIGN KEY ([ActiveAiAgentId]) REFERENCES [dbo].[NetworkCustomerServiceAiAgents] ([Id]) ON DELETE SET NULL;
            END

            IF COL_LENGTH(N'dbo.CustomerServiceMessages', N'AiAgentId') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CsMsg_AiAgent')
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceMessages]
                    ADD CONSTRAINT [FK_CsMsg_AiAgent]
                    FOREIGN KEY ([AiAgentId]) REFERENCES [dbo].[NetworkCustomerServiceAiAgents] ([Id]) ON DELETE SET NULL;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CsMsg_AiAgent')
                ALTER TABLE [dbo].[CustomerServiceMessages] DROP CONSTRAINT [FK_CsMsg_AiAgent];
            IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CsConv_ActiveAiAgent')
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP CONSTRAINT [FK_CsConv_ActiveAiAgent];

            IF OBJECT_ID(N'dbo.CustomerServiceAiMetricsDaily', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerServiceAiMetricsDaily];
            IF OBJECT_ID(N'dbo.NetworkCustomerServiceKnowledgeEntries', N'U') IS NOT NULL
                DROP TABLE [dbo].[NetworkCustomerServiceKnowledgeEntries];
            IF OBJECT_ID(N'dbo.NetworkCustomerServiceAiAgents', N'U') IS NOT NULL
                DROP TABLE [dbo].[NetworkCustomerServiceAiAgents];

            IF COL_LENGTH(N'dbo.CustomerServiceMessages', N'AiAgentId') IS NOT NULL
                ALTER TABLE [dbo].[CustomerServiceMessages] DROP COLUMN [AiAgentId];

            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'ActiveAiAgentId') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP CONSTRAINT [DF_CsConv_Priority];
                ALTER TABLE [dbo].[CustomerServiceConversations]
                    DROP COLUMN [ActiveAiAgentId], [IntentCategory], [Priority], [HandoffSummary];
            END

            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'AiDraftModeEnabled') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_AiDraft];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_AiAfter];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_AiBhStart];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_AiBhEnd];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    DROP COLUMN [AiDraftModeEnabled], [AiAfterHoursOnlyAutoReply],
                                 [AiBusinessHoursStartLocal], [AiBusinessHoursEndLocal];
            END
            """);
    }
}
