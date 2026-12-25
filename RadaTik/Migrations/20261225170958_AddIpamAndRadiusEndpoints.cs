using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadaTik.Migrations
{
    /// <inheritdoc />
    public partial class AddIpamAndRadiusEndpoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.IpamSubnets', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[IpamSubnets] (
                        [Id] int NOT NULL IDENTITY(1,1),
                        [NetworkId] int NOT NULL,
                        [Name] nvarchar(80) NOT NULL,
                        [Cidr] nvarchar(32) NOT NULL,
                        [Gateway] nvarchar(45) NULL,
                        [Vlan] int NULL,
                        [Notes] nvarchar(400) NULL,
                        [CreatedAtUtc] datetime2 NOT NULL,
                        CONSTRAINT [PK_IpamSubnets] PRIMARY KEY ([Id])
                    );
                END

                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_IpamSubnets_NetworkId_Cidr'
                      AND object_id = OBJECT_ID(N'dbo.IpamSubnets'))
                    CREATE UNIQUE INDEX [IX_IpamSubnets_NetworkId_Cidr]
                        ON [dbo].[IpamSubnets] ([NetworkId], [Cidr]);

                IF OBJECT_ID(N'dbo.RadiusEndpoints', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[RadiusEndpoints] (
                        [Id] int NOT NULL IDENTITY(1,1),
                        [NetworkId] int NOT NULL,
                        [Name] nvarchar(80) NOT NULL,
                        [Host] nvarchar(200) NOT NULL,
                        [AuthPort] int NOT NULL,
                        [AccountingPort] int NOT NULL,
                        [SecretProtected] nvarchar(800) NULL,
                        [Notes] nvarchar(400) NULL,
                        [CreatedAtUtc] datetime2 NOT NULL,
                        CONSTRAINT [PK_RadiusEndpoints] PRIMARY KEY ([Id])
                    );
                END

                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_RadiusEndpoints_NetworkId'
                      AND object_id = OBJECT_ID(N'dbo.RadiusEndpoints'))
                    CREATE INDEX [IX_RadiusEndpoints_NetworkId]
                        ON [dbo].[RadiusEndpoints] ([NetworkId]);

                IF OBJECT_ID(N'dbo.IpamAllocations', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[IpamAllocations] (
                        [Id] int NOT NULL IDENTITY(1,1),
                        [NetworkId] int NOT NULL,
                        [SubnetId] int NOT NULL,
                        [Address] nvarchar(45) NOT NULL,
                        [ClientId] int NULL,
                        [Label] nvarchar(120) NOT NULL,
                        [Notes] nvarchar(400) NULL,
                        [CreatedAtUtc] datetime2 NOT NULL,
                        CONSTRAINT [PK_IpamAllocations] PRIMARY KEY ([Id])
                    );
                END

                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_IpamAllocations_SubnetId_Address'
                      AND object_id = OBJECT_ID(N'dbo.IpamAllocations'))
                    CREATE UNIQUE INDEX [IX_IpamAllocations_SubnetId_Address]
                        ON [dbo].[IpamAllocations] ([SubnetId], [Address]);

                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_IpamAllocations_NetworkId'
                      AND object_id = OBJECT_ID(N'dbo.IpamAllocations'))
                    CREATE INDEX [IX_IpamAllocations_NetworkId]
                        ON [dbo].[IpamAllocations] ([NetworkId]);

                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_IpamAllocations_ClientId'
                      AND object_id = OBJECT_ID(N'dbo.IpamAllocations'))
                    CREATE INDEX [IX_IpamAllocations_ClientId]
                        ON [dbo].[IpamAllocations] ([ClientId]);

                IF NOT EXISTS (
                    SELECT 1 FROM sys.foreign_keys
                    WHERE name = N'FK_IpamAllocations_IpamSubnets_SubnetId')
                    ALTER TABLE [dbo].[IpamAllocations] WITH CHECK
                    ADD CONSTRAINT [FK_IpamAllocations_IpamSubnets_SubnetId]
                    FOREIGN KEY ([SubnetId]) REFERENCES [dbo].[IpamSubnets] ([Id]) ON DELETE CASCADE;

                IF NOT EXISTS (
                    SELECT 1 FROM sys.foreign_keys
                    WHERE name = N'FK_IpamAllocations_Clients_ClientId')
                    ALTER TABLE [dbo].[IpamAllocations] WITH CHECK
                    ADD CONSTRAINT [FK_IpamAllocations_Clients_ClientId]
                    FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id]) ON DELETE SET NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.IpamAllocations', N'U') IS NOT NULL
                    DROP TABLE [dbo].[IpamAllocations];
                IF OBJECT_ID(N'dbo.RadiusEndpoints', N'U') IS NOT NULL
                    DROP TABLE [dbo].[RadiusEndpoints];
                IF OBJECT_ID(N'dbo.IpamSubnets', N'U') IS NOT NULL
                    DROP TABLE [dbo].[IpamSubnets];
                """);
        }
    }
}
