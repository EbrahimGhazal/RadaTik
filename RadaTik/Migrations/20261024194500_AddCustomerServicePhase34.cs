using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261024194500_AddCustomerServicePhase34")]
public partial class AddCustomerServicePhase34 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'Channel') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations]
                    ADD [Channel] tinyint NOT NULL CONSTRAINT [DF_CsConv_Channel] DEFAULT (0),
                        [ExternalThreadId] nvarchar(64) NULL,
                        [IsProactive] bit NOT NULL CONSTRAINT [DF_CsConv_IsProactive] DEFAULT (0);
            END

            IF OBJECT_ID(N'dbo.NetworkCustomerServiceSettings', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[NetworkCustomerServiceSettings] (
                    [NetworkId] int NOT NULL,
                    [ProactiveOfflineEnabled] bit NOT NULL CONSTRAINT [DF_CsSet_Proactive] DEFAULT (0),
                    [OfflineThresholdDays] int NOT NULL CONSTRAINT [DF_CsSet_Days] DEFAULT (2),
                    [CreateConversationOnOffline] bit NOT NULL CONSTRAINT [DF_CsSet_CreateConv] DEFAULT (1),
                    [NotifyStaffOnOffline] bit NOT NULL CONSTRAINT [DF_CsSet_NotifyStaff] DEFAULT (1),
                    [NotifyClientOnOffline] bit NOT NULL CONSTRAINT [DF_CsSet_NotifyClient] DEFAULT (0),
                    [DailySummaryEnabled] bit NOT NULL CONSTRAINT [DF_CsSet_Daily] DEFAULT (1),
                    [DailySummaryHourLocal] int NOT NULL CONSTRAINT [DF_CsSet_Hour] DEFAULT (8),
                    [OutboundTelegramEnabled] bit NOT NULL CONSTRAINT [DF_CsSet_OutTg] DEFAULT (0),
                    [OutboundWhatsAppEnabled] bit NOT NULL CONSTRAINT [DF_CsSet_OutWa] DEFAULT (0),
                    [LastDailySummaryUtcDate] date NULL,
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [UpdatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_NetworkCustomerServiceSettings] PRIMARY KEY ([NetworkId]),
                    CONSTRAINT [FK_CsSet_Networks] FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id])
                );
            END

            IF OBJECT_ID(N'dbo.CustomerServiceOutreachLogs', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CustomerServiceOutreachLogs] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [CompanyNetworkId] int NOT NULL,
                    [ClientId] int NULL,
                    [ConversationId] int NULL,
                    [Kind] tinyint NOT NULL,
                    [DayUtc] date NOT NULL,
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [Success] bit NOT NULL CONSTRAINT [DF_CsOut_Success] DEFAULT (1),
                    [Note] nvarchar(500) NULL,
                    CONSTRAINT [PK_CustomerServiceOutreachLogs] PRIMARY KEY ([Id])
                );

                CREATE UNIQUE INDEX [UX_CsOut_Company_Client_Kind_Day]
                    ON [dbo].[CustomerServiceOutreachLogs] ([CompanyNetworkId], [ClientId], [Kind], [DayUtc])
                    WHERE [ClientId] IS NOT NULL;

                CREATE INDEX [IX_CsOut_Company_Kind_Day]
                    ON [dbo].[CustomerServiceOutreachLogs] ([CompanyNetworkId], [Kind], [DayUtc]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceOutreachLogs', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerServiceOutreachLogs];

            IF OBJECT_ID(N'dbo.NetworkCustomerServiceSettings', N'U') IS NOT NULL
                DROP TABLE [dbo].[NetworkCustomerServiceSettings];

            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'Channel') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP CONSTRAINT [DF_CsConv_Channel];
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP CONSTRAINT [DF_CsConv_IsProactive];
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP COLUMN [Channel], [ExternalThreadId], [IsProactive];
            END
            """);
    }
}
