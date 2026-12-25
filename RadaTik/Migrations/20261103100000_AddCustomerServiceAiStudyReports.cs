using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261103100000_AddCustomerServiceAiStudyReports")]
public partial class AddCustomerServiceAiStudyReports : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceAiStudyReports', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CustomerServiceAiStudyReports] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [NetworkId] int NOT NULL,
                    [CreatedByAiAgentId] int NULL,
                    [ConversationId] int NULL,
                    [Period] tinyint NOT NULL CONSTRAINT [DF_CsStudyRep_Period] DEFAULT (0),
                    [Status] tinyint NOT NULL CONSTRAINT [DF_CsStudyRep_Status] DEFAULT (1),
                    [Title] nvarchar(200) NOT NULL,
                    [SummaryArabic] nvarchar(max) NOT NULL,
                    [DepartmentsJson] nvarchar(max) NOT NULL,
                    [HumanActivityJson] nvarchar(max) NOT NULL,
                    [TrainingHintsJson] nvarchar(max) NOT NULL,
                    [PeriodFromUtc] datetime2 NOT NULL,
                    [PeriodToUtc] datetime2 NOT NULL,
                    [SampleCount] int NOT NULL CONSTRAINT [DF_CsStudyRep_Samples] DEFAULT (0),
                    [CreatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_CustomerServiceAiStudyReports] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsStudyRep_Network] FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_CsStudyRep_AiAgent] FOREIGN KEY ([CreatedByAiAgentId]) REFERENCES [dbo].[NetworkCustomerServiceAiAgents] ([Id])
                );
                CREATE INDEX [IX_CsStudyRep_Network_Created] ON [dbo].[CustomerServiceAiStudyReports] ([NetworkId], [CreatedAtUtc] DESC);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceAiStudyReports', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerServiceAiStudyReports];
            """);
    }
}
