using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261006183000_AddJournalEntrySource")]
public partial class AddJournalEntrySource : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.JournalEntries', N'SourceType') IS NULL
            BEGIN
                ALTER TABLE [dbo].[JournalEntries]
                    ADD [SourceType] int NOT NULL
                        CONSTRAINT [DF_JournalEntries_SourceType] DEFAULT 0;
            END

            IF COL_LENGTH(N'dbo.JournalEntries', N'SourceId') IS NULL
            BEGIN
                ALTER TABLE [dbo].[JournalEntries]
                    ADD [SourceId] int NULL;
            END

            IF NOT EXISTS (
                SELECT 1 FROM sys.indexes
                WHERE name = N'IX_JournalEntries_CompanyNetworkId_SourceType_SourceId'
                  AND object_id = OBJECT_ID(N'dbo.JournalEntries'))
            BEGIN
                CREATE INDEX [IX_JournalEntries_CompanyNetworkId_SourceType_SourceId]
                    ON [dbo].[JournalEntries] ([CompanyNetworkId], [SourceType], [SourceId]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (
                SELECT 1 FROM sys.indexes
                WHERE name = N'IX_JournalEntries_CompanyNetworkId_SourceType_SourceId'
                  AND object_id = OBJECT_ID(N'dbo.JournalEntries'))
            BEGIN
                DROP INDEX [IX_JournalEntries_CompanyNetworkId_SourceType_SourceId]
                    ON [dbo].[JournalEntries];
            END

            IF COL_LENGTH(N'dbo.JournalEntries', N'SourceId') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[JournalEntries] DROP COLUMN [SourceId];
            END

            IF COL_LENGTH(N'dbo.JournalEntries', N'SourceType') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[JournalEntries] DROP CONSTRAINT [DF_JournalEntries_SourceType];
                ALTER TABLE [dbo].[JournalEntries] DROP COLUMN [SourceType];
            END
            """);
    }
}
