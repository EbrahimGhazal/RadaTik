using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261102220000_AddClientLastCourtesyExtensionAt")]
public partial class AddClientLastCourtesyExtensionAt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.Clients', N'LastCourtesyExtensionAt') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Clients]
                ADD [LastCourtesyExtensionAt] datetime2 NULL;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.Clients', N'LastCourtesyExtensionAt') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[Clients] DROP COLUMN [LastCourtesyExtensionAt];
            END
            """);
    }
}
