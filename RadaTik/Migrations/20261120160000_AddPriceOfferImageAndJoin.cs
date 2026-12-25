using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261120160000_AddPriceOfferImageAndJoin")]
    public partial class AddPriceOfferImageAndJoin : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOffers', N'ImagePath') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOffers] ADD [ImagePath] nvarchar(500) NULL;

                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'JoinedAtUtc') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] ADD [JoinedAtUtc] datetime2 NULL;

                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'JoinPaymentReference') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] ADD [JoinPaymentReference] nvarchar(80) NULL;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'JoinPaymentReference') IS NOT NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP COLUMN [JoinPaymentReference];

                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'JoinedAtUtc') IS NOT NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP COLUMN [JoinedAtUtc];

                IF COL_LENGTH(N'dbo.CompanyPriceOffers', N'ImagePath') IS NOT NULL
                    ALTER TABLE [dbo].[CompanyPriceOffers] DROP COLUMN [ImagePath];
                """);
        }
    }
}
