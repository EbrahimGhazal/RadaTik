using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261112120000_AddClientMonthlyDownloadUsages")]
public partial class AddClientMonthlyDownloadUsages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ClientMonthlyDownloadUsages', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ClientMonthlyDownloadUsages] (
                    [Id] bigint NOT NULL IDENTITY(1,1),
                    [ClientId] int NOT NULL,
                    [MonthKey] nvarchar(7) NOT NULL,
                    [DownloadBytes] bigint NOT NULL CONSTRAINT [DF_ClientMonthlyDownloadUsages_DownloadBytes] DEFAULT (0),
                    [LastObservedRxBytes] bigint NULL,
                    [LastObservedAtUtc] datetime2 NULL,
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [UpdatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_ClientMonthlyDownloadUsages] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ClientMonthlyDownloadUsages_Clients_ClientId]
                        FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id]) ON DELETE CASCADE
                );

                CREATE UNIQUE INDEX [IX_ClientMonthlyDownloadUsages_ClientId_MonthKey]
                    ON [dbo].[ClientMonthlyDownloadUsages] ([ClientId], [MonthKey]);

                CREATE INDEX [IX_ClientMonthlyDownloadUsages_MonthKey]
                    ON [dbo].[ClientMonthlyDownloadUsages] ([MonthKey]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ClientMonthlyDownloadUsages', N'U') IS NOT NULL
            BEGIN
                DROP TABLE [dbo].[ClientMonthlyDownloadUsages];
            END
            """);
    }
}
