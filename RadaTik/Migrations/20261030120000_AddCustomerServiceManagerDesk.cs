using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261030120000_AddCustomerServiceManagerDesk")]
public partial class AddCustomerServiceManagerDesk : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'IsManagerDesk') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations]
                    ADD [IsManagerDesk] bit NOT NULL CONSTRAINT [DF_CsConv_IsManagerDesk] DEFAULT (0);
            END

            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'DeskProcessMode') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations]
                    ADD [DeskProcessMode] tinyint NOT NULL CONSTRAINT [DF_CsConv_DeskProcessMode] DEFAULT (0);
            END

            IF OBJECT_ID(N'dbo.CustomerServiceDeskParticipants', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CustomerServiceDeskParticipants] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [ConversationId] int NOT NULL,
                    [AiAgentId] int NOT NULL,
                    [SortOrder] int NOT NULL CONSTRAINT [DF_CsDeskPart_Sort] DEFAULT (0),
                    CONSTRAINT [PK_CustomerServiceDeskParticipants] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsDeskPart_Conversation] FOREIGN KEY ([ConversationId])
                        REFERENCES [dbo].[CustomerServiceConversations] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_CsDeskPart_AiAgent] FOREIGN KEY ([AiAgentId])
                        REFERENCES [dbo].[NetworkCustomerServiceAiAgents] ([Id])
                );
                CREATE INDEX [IX_CsDeskPart_Conversation]
                    ON [dbo].[CustomerServiceDeskParticipants] ([ConversationId], [SortOrder]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceDeskParticipants', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerServiceDeskParticipants];

            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'DeskProcessMode') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP CONSTRAINT [DF_CsConv_DeskProcessMode];
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP COLUMN [DeskProcessMode];
            END

            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'IsManagerDesk') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP CONSTRAINT [DF_CsConv_IsManagerDesk];
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP COLUMN [IsManagerDesk];
            END
            """);
    }
}
