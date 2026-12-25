using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261104120000_AddCustomerServiceAiWorkforce")]
public partial class AddCustomerServiceAiWorkforce : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceAiSlackAlerts', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CustomerServiceAiSlackAlerts] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [NetworkId] int NOT NULL,
                    [AiAgentId] int NOT NULL,
                    [DayLocal] date NOT NULL,
                    [ReasonArabic] nvarchar(500) NOT NULL,
                    [NotifiedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_CsAiSlackAlerts] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsAiSlack_Network] FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_CsAiSlack_Agent] FOREIGN KEY ([AiAgentId]) REFERENCES [dbo].[NetworkCustomerServiceAiAgents] ([Id]),
                    CONSTRAINT [UQ_CsAiSlack_DayAgent] UNIQUE ([NetworkId], [AiAgentId], [DayLocal])
                );
                CREATE INDEX [IX_CsAiSlack_Network_Day] ON [dbo].[CustomerServiceAiSlackAlerts] ([NetworkId], [DayLocal] DESC);
            END

            IF OBJECT_ID(N'dbo.CustomerServiceAiWorkReports', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CustomerServiceAiWorkReports] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [NetworkId] int NOT NULL,
                    [AiAgentId] int NULL,
                    [Period] tinyint NOT NULL,
                    [Title] nvarchar(200) NOT NULL,
                    [SummaryArabic] nvarchar(max) NOT NULL,
                    [PayloadJson] nvarchar(max) NOT NULL,
                    [PeriodFromLocal] datetime2 NOT NULL,
                    [PeriodToLocal] datetime2 NOT NULL,
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [CreatedByUserId] nvarchar(450) NULL,
                    CONSTRAINT [PK_CsAiWorkReports] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsAiWork_Network] FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_CsAiWork_Agent] FOREIGN KEY ([AiAgentId]) REFERENCES [dbo].[NetworkCustomerServiceAiAgents] ([Id])
                );
                CREATE INDEX [IX_CsAiWork_Network_Created] ON [dbo].[CustomerServiceAiWorkReports] ([NetworkId], [CreatedAtUtc] DESC);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceAiWorkReports', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerServiceAiWorkReports];
            IF OBJECT_ID(N'dbo.CustomerServiceAiSlackAlerts', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerServiceAiSlackAlerts];
            """);
    }
}
