using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261119120000_AddCompanyPriceOffers")]
    public partial class AddCompanyPriceOffers : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF OBJECT_ID(N'dbo.CompanyPriceOffers', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[CompanyPriceOffers] (
                        [Id] int NOT NULL IDENTITY(1,1),
                        [CompanyNetworkId] int NOT NULL,
                        [ScopeNetworkId] int NOT NULL,
                        [Scenario] int NOT NULL,
                        [Title] nvarchar(120) NOT NULL,
                        [Status] int NOT NULL CONSTRAINT [DF_CompanyPriceOffers_Status] DEFAULT (0),
                        [StartsOn] datetime2 NULL,
                        [EndsOn] datetime2 NULL,
                        [DiscountPercent] decimal(9,2) NULL,
                        [FixedAmountSyp] decimal(18,2) NULL,
                        [UnifiedPriceSyp] decimal(18,2) NULL,
                        [UsePercentTopUp] bit NOT NULL CONSTRAINT [DF_CompanyPriceOffers_UsePercentTopUp] DEFAULT (0),
                        [UsePercentPriceCut] bit NOT NULL CONSTRAINT [DF_CompanyPriceOffers_UsePercentPriceCut] DEFAULT (0),
                        [ApplyToAllClients] bit NOT NULL CONSTRAINT [DF_CompanyPriceOffers_ApplyToAllClients] DEFAULT (0),
                        [ExpiryWindowDays] int NULL,
                        [ActionMode] int NOT NULL CONSTRAINT [DF_CompanyPriceOffers_ActionMode] DEFAULT (0),
                        [CreateSocialPost] bit NOT NULL CONSTRAINT [DF_CompanyPriceOffers_CreateSocialPost] DEFAULT (1),
                        [SocialTopic] nvarchar(160) NULL,
                        [SocialDetail] nvarchar(400) NULL,
                        [Reason] nvarchar(200) NULL,
                        [ClientIdsJson] nvarchar(4000) NULL,
                        [ProfileIdsJson] nvarchar(2000) NULL,
                        [PreviousProfilePricesJson] nvarchar(max) NULL,
                        [SocialPostId] int NULL,
                        [ResultSummary] nvarchar(1000) NULL,
                        [CreatedByUserId] nvarchar(450) NOT NULL,
                        [CreatedByDisplayName] nvarchar(120) NULL,
                        [CreatedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_CompanyPriceOffers_CreatedAtUtc] DEFAULT (SYSUTCDATETIME()),
                        [AppliedAtUtc] datetime2 NULL,
                        [ClosedAtUtc] datetime2 NULL,
                        [RestoredPricesOnClose] bit NOT NULL CONSTRAINT [DF_CompanyPriceOffers_RestoredPricesOnClose] DEFAULT (0),
                        [UnsetVipOnClose] bit NOT NULL CONSTRAINT [DF_CompanyPriceOffers_UnsetVipOnClose] DEFAULT (0),
                        [AutoApplyToNewSubscribers] bit NOT NULL CONSTRAINT [DF_CompanyPriceOffers_AutoApplyToNewSubscribers] DEFAULT (0),
                        [AutoCloseRestorePrices] bit NOT NULL CONSTRAINT [DF_CompanyPriceOffers_AutoCloseRestorePrices] DEFAULT (1),
                        [AutoCloseUnsetVip] bit NOT NULL CONSTRAINT [DF_CompanyPriceOffers_AutoCloseUnsetVip] DEFAULT (0),
                        CONSTRAINT [PK_CompanyPriceOffers] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_CompanyPriceOffers_Networks_CompanyNetworkId]
                            FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE
                    );

                    CREATE INDEX [IX_CompanyPriceOffers_CompanyNetworkId_Status_CreatedAtUtc]
                        ON [dbo].[CompanyPriceOffers] ([CompanyNetworkId], [Status], [CreatedAtUtc]);

                    CREATE INDEX [IX_CompanyPriceOffers_CompanyNetworkId_Scenario]
                        ON [dbo].[CompanyPriceOffers] ([CompanyNetworkId], [Scenario]);
                END

                IF COL_LENGTH(N'dbo.CompanyPriceOffers', N'UsePercentPriceCut') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOffers]
                    ADD [UsePercentPriceCut] bit NOT NULL
                        CONSTRAINT [DF_CompanyPriceOffers_UsePercentPriceCut] DEFAULT (0);

                IF COL_LENGTH(N'dbo.CompanyPriceOffers', N'ApplyToAllClients') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOffers]
                    ADD [ApplyToAllClients] bit NOT NULL
                        CONSTRAINT [DF_CompanyPriceOffers_ApplyToAllClients] DEFAULT (0);

                IF COL_LENGTH(N'dbo.CompanyPriceOffers', N'ExpiryWindowDays') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOffers] ADD [ExpiryWindowDays] int NULL;

                IF COL_LENGTH(N'dbo.CompanyPriceOffers', N'ActionMode') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOffers]
                    ADD [ActionMode] int NOT NULL
                        CONSTRAINT [DF_CompanyPriceOffers_ActionMode] DEFAULT (0);

                IF COL_LENGTH(N'dbo.CompanyPriceOffers', N'AutoApplyToNewSubscribers') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOffers]
                    ADD [AutoApplyToNewSubscribers] bit NOT NULL
                        CONSTRAINT [DF_CompanyPriceOffers_AutoApplyToNewSubscribers] DEFAULT (0);

                IF COL_LENGTH(N'dbo.CompanyPriceOffers', N'AutoCloseRestorePrices') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOffers]
                    ADD [AutoCloseRestorePrices] bit NOT NULL
                        CONSTRAINT [DF_CompanyPriceOffers_AutoCloseRestorePrices] DEFAULT (1);

                IF COL_LENGTH(N'dbo.CompanyPriceOffers', N'AutoCloseUnsetVip') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOffers]
                    ADD [AutoCloseUnsetVip] bit NOT NULL
                        CONSTRAINT [DF_CompanyPriceOffers_AutoCloseUnsetVip] DEFAULT (0);
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF OBJECT_ID(N'dbo.CompanyPriceOffers', N'U') IS NOT NULL
                    DROP TABLE [dbo].[CompanyPriceOffers];
                """);
        }
    }
}
