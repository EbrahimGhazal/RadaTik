using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261007140000_AddTrafficAlertThresholdSettings")]
public partial class AddTrafficAlertThresholdSettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.MikroTikServers', N'TrafficAlertEnabled') IS NULL
            BEGIN
                ALTER TABLE [dbo].[MikroTikServers]
                    ADD [TrafficAlertEnabled] bit NOT NULL
                        CONSTRAINT [DF_MikroTikServers_TrafficAlertEnabled] DEFAULT (1);
            END

            IF COL_LENGTH(N'dbo.MikroTikServers', N'TrafficAlertRxWarnMbps') IS NULL
            BEGIN
                ALTER TABLE [dbo].[MikroTikServers]
                    ADD [TrafficAlertRxWarnMbps] float NULL;
            END

            IF COL_LENGTH(N'dbo.MikroTikServers', N'TrafficAlertTxWarnMbps') IS NULL
            BEGIN
                ALTER TABLE [dbo].[MikroTikServers]
                    ADD [TrafficAlertTxWarnMbps] float NULL;
            END

            IF COL_LENGTH(N'dbo.MikroTikInterfaceCatalogEntries', N'TrafficAlertEnabled') IS NULL
            BEGIN
                ALTER TABLE [dbo].[MikroTikInterfaceCatalogEntries]
                    ADD [TrafficAlertEnabled] bit NOT NULL
                        CONSTRAINT [DF_MikroTikInterfaceCatalogEntries_TrafficAlertEnabled] DEFAULT (0);
            END

            IF COL_LENGTH(N'dbo.MikroTikInterfaceCatalogEntries', N'TrafficAlertRxWarnMbps') IS NULL
            BEGIN
                ALTER TABLE [dbo].[MikroTikInterfaceCatalogEntries]
                    ADD [TrafficAlertRxWarnMbps] float NULL;
            END

            IF COL_LENGTH(N'dbo.MikroTikInterfaceCatalogEntries', N'TrafficAlertTxWarnMbps') IS NULL
            BEGIN
                ALTER TABLE [dbo].[MikroTikInterfaceCatalogEntries]
                    ADD [TrafficAlertTxWarnMbps] float NULL;
            END

            IF NOT EXISTS (
                SELECT 1 FROM sys.indexes
                WHERE name = N'IX_MikroTikInterfaceCatalogEntries_MikroTikServerId_TrafficAlertEnabled'
                  AND object_id = OBJECT_ID(N'dbo.MikroTikInterfaceCatalogEntries'))
            BEGIN
                CREATE INDEX [IX_MikroTikInterfaceCatalogEntries_MikroTikServerId_TrafficAlertEnabled]
                    ON [dbo].[MikroTikInterfaceCatalogEntries] ([MikroTikServerId], [TrafficAlertEnabled]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (
                SELECT 1 FROM sys.indexes
                WHERE name = N'IX_MikroTikInterfaceCatalogEntries_MikroTikServerId_TrafficAlertEnabled'
                  AND object_id = OBJECT_ID(N'dbo.MikroTikInterfaceCatalogEntries'))
            BEGIN
                DROP INDEX [IX_MikroTikInterfaceCatalogEntries_MikroTikServerId_TrafficAlertEnabled]
                    ON [dbo].[MikroTikInterfaceCatalogEntries];
            END

            IF COL_LENGTH(N'dbo.MikroTikInterfaceCatalogEntries', N'TrafficAlertTxWarnMbps') IS NOT NULL
                ALTER TABLE [dbo].[MikroTikInterfaceCatalogEntries] DROP COLUMN [TrafficAlertTxWarnMbps];

            IF COL_LENGTH(N'dbo.MikroTikInterfaceCatalogEntries', N'TrafficAlertRxWarnMbps') IS NOT NULL
                ALTER TABLE [dbo].[MikroTikInterfaceCatalogEntries] DROP COLUMN [TrafficAlertRxWarnMbps];

            IF COL_LENGTH(N'dbo.MikroTikInterfaceCatalogEntries', N'TrafficAlertEnabled') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[MikroTikInterfaceCatalogEntries] DROP CONSTRAINT [DF_MikroTikInterfaceCatalogEntries_TrafficAlertEnabled];
                ALTER TABLE [dbo].[MikroTikInterfaceCatalogEntries] DROP COLUMN [TrafficAlertEnabled];
            END

            IF COL_LENGTH(N'dbo.MikroTikServers', N'TrafficAlertTxWarnMbps') IS NOT NULL
                ALTER TABLE [dbo].[MikroTikServers] DROP COLUMN [TrafficAlertTxWarnMbps];

            IF COL_LENGTH(N'dbo.MikroTikServers', N'TrafficAlertRxWarnMbps') IS NOT NULL
                ALTER TABLE [dbo].[MikroTikServers] DROP COLUMN [TrafficAlertRxWarnMbps];

            IF COL_LENGTH(N'dbo.MikroTikServers', N'TrafficAlertEnabled') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[MikroTikServers] DROP CONSTRAINT [DF_MikroTikServers_TrafficAlertEnabled];
                ALTER TABLE [dbo].[MikroTikServers] DROP COLUMN [TrafficAlertEnabled];
            END
            """);
    }
}
