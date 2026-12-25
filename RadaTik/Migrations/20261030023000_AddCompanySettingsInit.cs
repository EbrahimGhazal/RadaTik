using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261030023000_AddCompanySettingsInit")]
public partial class AddCompanySettingsInit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CompanySettings', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CompanySettings] (
                    [Id] int NOT NULL IDENTITY,
                    [CompanyNetworkId] int NOT NULL,
                    [OwnershipType] int NOT NULL,
                    [SetupCompleted] bit NOT NULL CONSTRAINT [DF_CompanySettings_SetupCompleted] DEFAULT (0),
                    [SetupCompletedAtUtc] datetime2 NULL,
                    [DistributionFeePercent] decimal(9,4) NOT NULL CONSTRAINT [DF_CompanySettings_DistributionFeePercent] DEFAULT (0),
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [UpdatedAtUtc] datetime2 NOT NULL,
                    [UpdatedByUserId] nvarchar(450) NULL,
                    CONSTRAINT [PK_CompanySettings] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CompanySettings_Networks_CompanyNetworkId]
                        FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                    CONSTRAINT [FK_CompanySettings_AspNetUsers_UpdatedByUserId]
                        FOREIGN KEY ([UpdatedByUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE NO ACTION
                );
                CREATE UNIQUE INDEX [IX_CompanySettings_CompanyNetworkId]
                    ON [dbo].[CompanySettings] ([CompanyNetworkId]);
                CREATE INDEX [IX_CompanySettings_UpdatedByUserId]
                    ON [dbo].[CompanySettings] ([UpdatedByUserId]);
            END

            IF OBJECT_ID(N'dbo.CompanyPartners', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CompanyPartners] (
                    [Id] int NOT NULL IDENTITY,
                    [CompanyNetworkId] int NOT NULL,
                    [UserId] nvarchar(450) NOT NULL,
                    [DisplayName] nvarchar(150) NOT NULL,
                    [SharePercent] decimal(9,4) NOT NULL,
                    [IsActive] bit NOT NULL CONSTRAINT [DF_CompanyPartners_IsActive] DEFAULT (1),
                    [IsFounder] bit NOT NULL CONSTRAINT [DF_CompanyPartners_IsFounder] DEFAULT (0),
                    [CreatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_CompanyPartners] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CompanyPartners_Networks_CompanyNetworkId]
                        FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                    CONSTRAINT [FK_CompanyPartners_AspNetUsers_UserId]
                        FOREIGN KEY ([UserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE NO ACTION
                );
                CREATE INDEX [IX_CompanyPartners_CompanyNetworkId]
                    ON [dbo].[CompanyPartners] ([CompanyNetworkId]);
                CREATE UNIQUE INDEX [IX_CompanyPartners_CompanyNetworkId_UserId]
                    ON [dbo].[CompanyPartners] ([CompanyNetworkId], [UserId]);
            END

            IF OBJECT_ID(N'dbo.CompanyZakatPolicies', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CompanyZakatPolicies] (
                    [Id] int NOT NULL IDENTITY,
                    [CompanyNetworkId] int NOT NULL,
                    [Enabled] bit NOT NULL CONSTRAINT [DF_CompanyZakatPolicies_Enabled] DEFAULT (0),
                    [Basis] int NOT NULL,
                    [AmountOrRate] decimal(18,4) NOT NULL CONSTRAINT [DF_CompanyZakatPolicies_AmountOrRate] DEFAULT (0),
                    [Frequency] int NOT NULL,
                    [Currency] int NOT NULL CONSTRAINT [DF_CompanyZakatPolicies_Currency] DEFAULT (0),
                    [UpdatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_CompanyZakatPolicies] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CompanyZakatPolicies_Networks_CompanyNetworkId]
                        FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION
                );
                CREATE UNIQUE INDEX [IX_CompanyZakatPolicies_CompanyNetworkId]
                    ON [dbo].[CompanyZakatPolicies] ([CompanyNetworkId]);
            END

            IF OBJECT_ID(N'dbo.CompanySettingsChangeRequests', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CompanySettingsChangeRequests] (
                    [Id] int NOT NULL IDENTITY,
                    [CompanyNetworkId] int NOT NULL,
                    [RequestedByUserId] nvarchar(450) NOT NULL,
                    [Status] int NOT NULL,
                    [IsInitialSetup] bit NOT NULL CONSTRAINT [DF_CompanySettingsChangeRequests_IsInitialSetup] DEFAULT (0),
                    [PayloadJson] nvarchar(max) NOT NULL,
                    [Summary] nvarchar(500) NULL,
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [ResolvedAtUtc] datetime2 NULL,
                    CONSTRAINT [PK_CompanySettingsChangeRequests] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CompanySettingsChangeRequests_Networks_CompanyNetworkId]
                        FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                    CONSTRAINT [FK_CompanySettingsChangeRequests_AspNetUsers_RequestedByUserId]
                        FOREIGN KEY ([RequestedByUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE NO ACTION
                );
                CREATE INDEX [IX_CompanySettingsChangeRequests_CompanyNetworkId_Status]
                    ON [dbo].[CompanySettingsChangeRequests] ([CompanyNetworkId], [Status]);
            END

            IF OBJECT_ID(N'dbo.CompanySettingsChangeApprovals', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CompanySettingsChangeApprovals] (
                    [Id] int NOT NULL IDENTITY,
                    [ChangeRequestId] int NOT NULL,
                    [CompanyNetworkId] int NOT NULL,
                    [PartnerUserId] nvarchar(450) NOT NULL,
                    [Decision] int NOT NULL,
                    [DecidedAtUtc] datetime2 NULL,
                    [Note] nvarchar(500) NULL,
                    CONSTRAINT [PK_CompanySettingsChangeApprovals] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CompanySettingsChangeApprovals_ChangeRequests]
                        FOREIGN KEY ([ChangeRequestId]) REFERENCES [dbo].[CompanySettingsChangeRequests] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_CompanySettingsChangeApprovals_Networks_CompanyNetworkId]
                        FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                    CONSTRAINT [FK_CompanySettingsChangeApprovals_AspNetUsers_PartnerUserId]
                        FOREIGN KEY ([PartnerUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE NO ACTION
                );
                CREATE UNIQUE INDEX [IX_CompanySettingsChangeApprovals_ChangeRequestId_PartnerUserId]
                    ON [dbo].[CompanySettingsChangeApprovals] ([ChangeRequestId], [PartnerUserId]);
                CREATE INDEX [IX_CompanySettingsChangeApprovals_CompanyNetworkId]
                    ON [dbo].[CompanySettingsChangeApprovals] ([CompanyNetworkId]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CompanySettingsChangeApprovals', N'U') IS NOT NULL DROP TABLE [dbo].[CompanySettingsChangeApprovals];
            IF OBJECT_ID(N'dbo.CompanySettingsChangeRequests', N'U') IS NOT NULL DROP TABLE [dbo].[CompanySettingsChangeRequests];
            IF OBJECT_ID(N'dbo.CompanyZakatPolicies', N'U') IS NOT NULL DROP TABLE [dbo].[CompanyZakatPolicies];
            IF OBJECT_ID(N'dbo.CompanyPartners', N'U') IS NOT NULL DROP TABLE [dbo].[CompanyPartners];
            IF OBJECT_ID(N'dbo.CompanySettings', N'U') IS NOT NULL DROP TABLE [dbo].[CompanySettings];
            """);
    }
}
