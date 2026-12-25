using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261023121500_AddClientLastSeenOnlineUtc")]
public partial class AddClientLastSeenOnlineUtc : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.Clients', N'LastSeenOnlineUtc') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Clients]
                    ADD [LastSeenOnlineUtc] datetime2 NULL;
            END

            IF NOT EXISTS (
                SELECT 1 FROM sys.indexes
                WHERE name = N'IX_Clients_Network_Active_LastSeenOnline'
                  AND object_id = OBJECT_ID(N'dbo.Clients'))
            BEGIN
                CREATE NONCLUSTERED INDEX [IX_Clients_Network_Active_LastSeenOnline]
                    ON [dbo].[Clients] ([NetworkId], [IsActive], [LastSeenOnlineUtc]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (
                SELECT 1 FROM sys.indexes
                WHERE name = N'IX_Clients_Network_Active_LastSeenOnline'
                  AND object_id = OBJECT_ID(N'dbo.Clients'))
            BEGIN
                DROP INDEX [IX_Clients_Network_Active_LastSeenOnline] ON [dbo].[Clients];
            END

            IF COL_LENGTH(N'dbo.Clients', N'LastSeenOnlineUtc') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[Clients] DROP COLUMN [LastSeenOnlineUtc];
            END
            """);
    }
}
