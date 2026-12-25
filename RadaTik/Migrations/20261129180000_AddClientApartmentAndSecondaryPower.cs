using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261129180000_AddClientApartmentAndSecondaryPower")]
public partial class AddClientApartmentAndSecondaryPower : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.Clients', N'Apartment') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Clients]
                    ADD [Apartment] nvarchar(50) NULL;
            END

            IF COL_LENGTH(N'dbo.Clients', N'SecondaryPowerSource') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Clients]
                    ADD [SecondaryPowerSource] nvarchar(100) NULL;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.Clients', N'Apartment') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[Clients] DROP COLUMN [Apartment];
            END

            IF COL_LENGTH(N'dbo.Clients', N'SecondaryPowerSource') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[Clients] DROP COLUMN [SecondaryPowerSource];
            END
            """);
    }
}
