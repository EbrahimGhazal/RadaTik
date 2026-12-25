using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261101100000_AddCustomerServiceAiTechnicalReports")]
public partial class AddCustomerServiceAiTechnicalReports : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceAiTechnicalReports', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CustomerServiceAiTechnicalReports] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [NetworkId] int NOT NULL,
                    [CreatedByAiAgentId] int NULL,
                    [ConversationId] int NULL,
                    [Period] tinyint NOT NULL CONSTRAINT [DF_CsTechRep_Period] DEFAULT (0),
                    [Status] tinyint NOT NULL CONSTRAINT [DF_CsTechRep_Status] DEFAULT (1),
                    [Title] nvarchar(200) NOT NULL,
                    [SummaryArabic] nvarchar(max) NOT NULL,
                    [ChartJson] nvarchar(max) NOT NULL,
                    [StatsJson] nvarchar(max) NOT NULL,
                    [PeriodFromUtc] datetime2 NOT NULL,
                    [PeriodToUtc] datetime2 NOT NULL,
                    [SampleCount] int NOT NULL CONSTRAINT [DF_CsTechRep_Samples] DEFAULT (0),
                    [CreatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_CustomerServiceAiTechnicalReports] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsTechRep_Network] FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_CsTechRep_AiAgent] FOREIGN KEY ([CreatedByAiAgentId]) REFERENCES [dbo].[NetworkCustomerServiceAiAgents] ([Id])
                );
                CREATE INDEX [IX_CsTechRep_Network_Created] ON [dbo].[CustomerServiceAiTechnicalReports] ([NetworkId], [CreatedAtUtc] DESC);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceAiTechnicalReports', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerServiceAiTechnicalReports];
            """);
    }
}
