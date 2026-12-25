using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadaTik.Migrations
{
    /// <inheritdoc />
    public partial class AddMikroTikInterfaceTrafficSamples : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ClientServerPresences / ActiveServingServerId already applied by
            // 20260922093000_AddClientServerPresence — only add interface samples here.
            migrationBuilder.Sql(
                """
                IF OBJECT_ID(N'dbo.MikroTikInterfaceTrafficSamples', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[MikroTikInterfaceTrafficSamples] (
                        [Id] bigint NOT NULL IDENTITY(1,1),
                        [NetworkId] int NOT NULL,
                        [MikroTikServerId] int NOT NULL,
                        [InterfaceName] nvarchar(128) NOT NULL,
                        [CapturedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_MikroTikInterfaceTrafficSamples_CapturedAtUtc] DEFAULT (GETUTCDATE()),
                        [RxBps] float NOT NULL,
                        [TxBps] float NOT NULL,
                        CONSTRAINT [PK_MikroTikInterfaceTrafficSamples] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_MikroTikInterfaceTrafficSamples_MikroTikServers_MikroTikServerId]
                            FOREIGN KEY ([MikroTikServerId]) REFERENCES [dbo].[MikroTikServers] ([Id]) ON DELETE CASCADE,
                        CONSTRAINT [FK_MikroTikInterfaceTrafficSamples_Networks_NetworkId]
                            FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION
                    );

                    CREATE INDEX [IX_MikroTikInterfaceTrafficSamples_MikroTikServerId_CapturedAtUtc]
                        ON [dbo].[MikroTikInterfaceTrafficSamples] ([MikroTikServerId], [CapturedAtUtc]);
                    CREATE INDEX [IX_MikroTikInterfaceTrafficSamples_MikroTikServerId_InterfaceName_CapturedAtUtc]
                        ON [dbo].[MikroTikInterfaceTrafficSamples] ([MikroTikServerId], [InterfaceName], [CapturedAtUtc]);
                    CREATE INDEX [IX_MikroTikInterfaceTrafficSamples_NetworkId_CapturedAtUtc]
                        ON [dbo].[MikroTikInterfaceTrafficSamples] ([NetworkId], [CapturedAtUtc]);
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF OBJECT_ID(N'dbo.MikroTikInterfaceTrafficSamples', N'U') IS NOT NULL
                    DROP TABLE [dbo].[MikroTikInterfaceTrafficSamples];
                """);
        }
    }
}
