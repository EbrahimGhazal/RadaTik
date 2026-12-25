using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadaTik.Migrations
{
    public partial class AddClientLookupIndexes : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_Clients_AccountExpirationDate'
                      AND object_id = OBJECT_ID(N'dbo.Clients'))
                    CREATE INDEX [IX_Clients_AccountExpirationDate]
                        ON [dbo].[Clients] ([AccountExpirationDate]);

                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_Clients_PhoneNumber'
                      AND object_id = OBJECT_ID(N'dbo.Clients'))
                    CREATE INDEX [IX_Clients_PhoneNumber]
                        ON [dbo].[Clients] ([PhoneNumber]);
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_Clients_PhoneNumber'
                      AND object_id = OBJECT_ID(N'dbo.Clients'))
                    DROP INDEX [IX_Clients_PhoneNumber] ON [dbo].[Clients];

                IF EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_Clients_AccountExpirationDate'
                      AND object_id = OBJECT_ID(N'dbo.Clients'))
                    DROP INDEX [IX_Clients_AccountExpirationDate] ON [dbo].[Clients];
                """);
        }
    }
}
