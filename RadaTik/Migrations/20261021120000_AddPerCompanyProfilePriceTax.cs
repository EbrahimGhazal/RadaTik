using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261021120000_AddPerCompanyProfilePriceTax")]
public partial class AddPerCompanyProfilePriceTax : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.Networks', N'ProfilePriceTaxPercentage') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Networks]
                    ADD [ProfilePriceTaxPercentage] decimal(5,2) NULL;
            END

            IF COL_LENGTH(N'dbo.JoinRequests', N'ProfilePriceTaxPercentage') IS NULL
            BEGIN
                ALTER TABLE [dbo].[JoinRequests]
                    ADD [ProfilePriceTaxPercentage] decimal(5,2) NULL;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.Networks', N'ProfilePriceTaxPercentage') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[Networks] DROP COLUMN [ProfilePriceTaxPercentage];
            END

            IF COL_LENGTH(N'dbo.JoinRequests', N'ProfilePriceTaxPercentage') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[JoinRequests] DROP COLUMN [ProfilePriceTaxPercentage];
            END
            """);
    }
}
