using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261020123000_AddAccountingPeriodCloses")]
public partial class AddAccountingPeriodCloses : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.AccountingPeriodCloses', N'U') IS NULL
            BEGIN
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
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.AccountingPeriodCloses', N'U') IS NOT NULL
            BEGIN
                DROP TABLE [dbo].[AccountingPeriodCloses];
            END
            """);
    }
}
