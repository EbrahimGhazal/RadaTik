using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261112150000_AddDocumentStampAndSignature")]
public partial class AddDocumentStampAndSignature : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanyDocumentAppearances', N'StampImagePath') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CompanyDocumentAppearances]
                ADD [StampImagePath] nvarchar(500) NULL;
            END

            IF COL_LENGTH(N'dbo.CompanyDocumentAppearances', N'SignatureImagePath') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CompanyDocumentAppearances]
                ADD [SignatureImagePath] nvarchar(500) NULL;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanyDocumentAppearances', N'SignatureImagePath') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CompanyDocumentAppearances]
                DROP COLUMN [SignatureImagePath];
            END

            IF COL_LENGTH(N'dbo.CompanyDocumentAppearances', N'StampImagePath') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CompanyDocumentAppearances]
                DROP COLUMN [StampImagePath];
            END
            """);
    }
}
