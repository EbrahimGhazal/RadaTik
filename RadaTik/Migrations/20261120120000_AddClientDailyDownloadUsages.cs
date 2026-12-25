using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261120120000_AddClientDailyDownloadUsages")]
public partial class AddClientDailyDownloadUsages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ClientDailyDownloadUsages', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ClientDailyDownloadUsages] (
                    [Id] bigint NOT NULL IDENTITY(1,1),
                    [ClientId] int NOT NULL,
                    [DayKey] nvarchar(10) NOT NULL,
                    [DownloadBytes] bigint NOT NULL CONSTRAINT [DF_ClientDailyDownloadUsages_DownloadBytes] DEFAULT (0),
                    [LastObservedRxBytes] bigint NULL,
                    [LastObservedAtUtc] datetime2 NULL,
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [UpdatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_ClientDailyDownloadUsages] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ClientDailyDownloadUsages_Clients_ClientId]
                        FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id]) ON DELETE CASCADE
                );

                CREATE UNIQUE INDEX [IX_ClientDailyDownloadUsages_ClientId_DayKey]
                    ON [dbo].[ClientDailyDownloadUsages] ([ClientId], [DayKey]);

                CREATE INDEX [IX_ClientDailyDownloadUsages_DayKey]
                    ON [dbo].[ClientDailyDownloadUsages] ([DayKey]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ClientDailyDownloadUsages', N'U') IS NOT NULL
            BEGIN
                DROP TABLE [dbo].[ClientDailyDownloadUsages];
            END
            """);
    }
}
