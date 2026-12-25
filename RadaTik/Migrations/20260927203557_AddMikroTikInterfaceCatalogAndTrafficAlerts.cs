using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadaTik.Migrations
{
    /// <inheritdoc />
    public partial class AddMikroTikInterfaceCatalogAndTrafficAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF OBJECT_ID(N'dbo.MikroTikInterfaceCatalogEntries', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[MikroTikInterfaceCatalogEntries] (
                        [Id] bigint NOT NULL IDENTITY(1,1),
                        [MikroTikServerId] int NOT NULL,
                        [NetworkId] int NOT NULL,
                        [InterfaceName] nvarchar(128) NOT NULL,
                        [Type] nvarchar(64) NOT NULL,
                        [Running] bit NOT NULL,
                        [IsBridge] bit NOT NULL,
                        [MemberOfBridge] nvarchar(128) NULL,
                        [UpdatedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_MikroTikInterfaceCatalogEntries_UpdatedAtUtc] DEFAULT (GETUTCDATE()),
                        CONSTRAINT [PK_MikroTikInterfaceCatalogEntries] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_MikroTikInterfaceCatalogEntries_MikroTikServers_MikroTikServerId]
                            FOREIGN KEY ([MikroTikServerId]) REFERENCES [dbo].[MikroTikServers] ([Id]) ON DELETE CASCADE
                    );
                    CREATE UNIQUE INDEX [IX_MikroTikInterfaceCatalogEntries_MikroTikServerId_InterfaceName]
                        ON [dbo].[MikroTikInterfaceCatalogEntries] ([MikroTikServerId], [InterfaceName]);
                    CREATE INDEX [IX_MikroTikInterfaceCatalogEntries_NetworkId]
                        ON [dbo].[MikroTikInterfaceCatalogEntries] ([NetworkId]);
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF OBJECT_ID(N'dbo.MikroTikInterfaceCatalogEntries', N'U') IS NOT NULL
                    DROP TABLE [dbo].[MikroTikInterfaceCatalogEntries];
                """);
        }
    }
}
