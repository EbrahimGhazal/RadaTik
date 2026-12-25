using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadaTik.Migrations
{
    /// <inheritdoc />
    public partial class AddMikroTikSyncOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.MikroTikSyncOutbox', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[MikroTikSyncOutbox] (
                        [Id] bigint NOT NULL IDENTITY(1,1),
                        [EntityType] nvarchar(32) NOT NULL,
                        [EntityId] int NOT NULL,
                        [Action] int NOT NULL,
                        [ServerId] int NULL,
                        [UserName] nvarchar(128) NULL,
                        [ProfileName] nvarchar(128) NULL,
                        [Status] int NOT NULL,
                        [AttemptCount] int NOT NULL,
                        [CreatedAtUtc] datetime2 NOT NULL,
                        [AvailableAtUtc] datetime2 NOT NULL,
                        [LockedUntilUtc] datetime2 NULL,
                        [CompletedAtUtc] datetime2 NULL,
                        [LastError] nvarchar(1000) NULL,
                        CONSTRAINT [PK_MikroTikSyncOutbox] PRIMARY KEY ([Id])
                    );
                END

                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_MikroTikSyncOutbox_EntityType_EntityId'
                      AND object_id = OBJECT_ID(N'dbo.MikroTikSyncOutbox'))
                    CREATE INDEX [IX_MikroTikSyncOutbox_EntityType_EntityId]
                        ON [dbo].[MikroTikSyncOutbox] ([EntityType], [EntityId]);

                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_MikroTikSyncOutbox_Status_AvailableAtUtc_Id'
                      AND object_id = OBJECT_ID(N'dbo.MikroTikSyncOutbox'))
                    CREATE INDEX [IX_MikroTikSyncOutbox_Status_AvailableAtUtc_Id]
                        ON [dbo].[MikroTikSyncOutbox] ([Status], [AvailableAtUtc], [Id]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.MikroTikSyncOutbox', N'U') IS NOT NULL
                    DROP TABLE [dbo].[MikroTikSyncOutbox];
                """);
        }
    }
}
