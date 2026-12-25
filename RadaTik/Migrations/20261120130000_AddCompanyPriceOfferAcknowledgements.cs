using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261120130000_AddCompanyPriceOfferAcknowledgements")]
    public partial class AddCompanyPriceOfferAcknowledgements : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF OBJECT_ID(N'dbo.CompanyPriceOfferAcknowledgements', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[CompanyPriceOfferAcknowledgements] (
                        [Id] int NOT NULL IDENTITY(1,1),
                        [OfferId] int NOT NULL,
                        [ClientId] int NOT NULL,
                        [SeenAtUtc] datetime2 NOT NULL CONSTRAINT [DF_CompanyPriceOfferAcknowledgements_SeenAtUtc] DEFAULT (SYSUTCDATETIME()),
                        [ConfirmedByUserId] nvarchar(200) NULL,
                        [Confirmed] bit NOT NULL CONSTRAINT [DF_CompanyPriceOfferAcknowledgements_Confirmed] DEFAULT (0),
                        CONSTRAINT [PK_CompanyPriceOfferAcknowledgements] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_CompanyPriceOfferAcknowledgements_Offers]
                            FOREIGN KEY ([OfferId]) REFERENCES [dbo].[CompanyPriceOffers] ([Id]) ON DELETE CASCADE,
                        CONSTRAINT [FK_CompanyPriceOfferAcknowledgements_Clients]
                            FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id])
                    );

                    CREATE UNIQUE INDEX [IX_CompanyPriceOfferAcknowledgements_OfferId_ClientId]
                        ON [dbo].[CompanyPriceOfferAcknowledgements] ([OfferId], [ClientId]);

                    CREATE INDEX [IX_CompanyPriceOfferAcknowledgements_ClientId_Confirmed]
                        ON [dbo].[CompanyPriceOfferAcknowledgements] ([ClientId], [Confirmed]);
                END
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF OBJECT_ID(N'dbo.CompanyPriceOfferAcknowledgements', N'U') IS NOT NULL
                    DROP TABLE [dbo].[CompanyPriceOfferAcknowledgements];
                """);
        }
    }
}
