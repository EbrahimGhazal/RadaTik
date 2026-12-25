using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261030120000_AddAiTeamReferAndReport")]
public partial class AddAiTeamReferAndReport : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'AiReferralSummary') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations]
                    ADD [AiReferralSummary] nvarchar(2000) NULL,
                        [ReferredToAiAgentId] int NULL;
            END

            IF NOT EXISTS (
                SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CsConv_ReferredAiAgent')
               AND COL_LENGTH(N'dbo.CustomerServiceConversations', N'ReferredToAiAgentId') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations] WITH CHECK
                ADD CONSTRAINT [FK_CsConv_ReferredAiAgent]
                    FOREIGN KEY ([ReferredToAiAgentId])
                    REFERENCES [dbo].[NetworkCustomerServiceAiAgents] ([Id]);
            END

            IF COL_LENGTH(N'dbo.CustomerServiceAiMetricsDaily', N'Referrals') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceAiMetricsDaily]
                    ADD [Referrals] int NOT NULL CONSTRAINT [DF_CsAiMet_Referrals] DEFAULT (0);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CsConv_ReferredAiAgent')
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP CONSTRAINT [FK_CsConv_ReferredAiAgent];

            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'AiReferralSummary') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations]
                    DROP COLUMN [AiReferralSummary], [ReferredToAiAgentId];
            END

            IF COL_LENGTH(N'dbo.CustomerServiceAiMetricsDaily', N'Referrals') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceAiMetricsDaily] DROP CONSTRAINT [DF_CsAiMet_Referrals];
                ALTER TABLE [dbo].[CustomerServiceAiMetricsDaily] DROP COLUMN [Referrals];
            END
            """);
    }
}
