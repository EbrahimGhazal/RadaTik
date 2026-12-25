using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261006120000_AddUserAddressCoordinates")]
public partial class AddUserAddressCoordinates : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.AspNetUsers', N'AddressLatitude') IS NULL
            BEGIN
                ALTER TABLE [dbo].[AspNetUsers]
                    ADD [AddressLatitude] float NULL;
            END

            IF COL_LENGTH(N'dbo.AspNetUsers', N'AddressLongitude') IS NULL
            BEGIN
                ALTER TABLE [dbo].[AspNetUsers]
                    ADD [AddressLongitude] float NULL;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.AspNetUsers', N'AddressLatitude') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[AspNetUsers] DROP COLUMN [AddressLatitude];
            END

            IF COL_LENGTH(N'dbo.AspNetUsers', N'AddressLongitude') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[AspNetUsers] DROP COLUMN [AddressLongitude];
            END
            """);
    }
}
