using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadaTik.Migrations
{
    /// <inheritdoc />
    public partial class AddMikroTikProgramProjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.MikroTikProgramProjects', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[MikroTikProgramProjects] (
                        [Id] int NOT NULL IDENTITY(1,1),
                        [NetworkId] int NOT NULL,
                        [Title] nvarchar(200) NOT NULL,
                        [ScenarioKey] nvarchar(40) NOT NULL,
                        [TargetMode] tinyint NOT NULL,
                        [WorkMode] tinyint NOT NULL,
                        [BoardModel] nvarchar(120) NOT NULL,
                        [RouterOsMajor] tinyint NOT NULL,
                        [IntentJson] nvarchar(max) NOT NULL,
                        [ScriptBody] nvarchar(max) NOT NULL,
                        [Instructions] nvarchar(max) NOT NULL,
                        [Warnings] nvarchar(max) NULL,
                        [RiskFlagsJson] nvarchar(max) NOT NULL,
                        [Status] tinyint NOT NULL,
                        [CreatedByUserId] nvarchar(450) NULL,
                        [CreatedAtUtc] datetime2 NOT NULL,
                        [UpdatedAtUtc] datetime2 NOT NULL,
                        CONSTRAINT [PK_MikroTikProgramProjects] PRIMARY KEY ([Id])
                    );
                END

                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_MikroTikProgramProjects_NetworkId_UpdatedAtUtc'
                      AND object_id = OBJECT_ID(N'dbo.MikroTikProgramProjects'))
                    CREATE INDEX [IX_MikroTikProgramProjects_NetworkId_UpdatedAtUtc]
                        ON [dbo].[MikroTikProgramProjects] ([NetworkId], [UpdatedAtUtc]);

                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_MikroTikProgramProjects_NetworkId_ScenarioKey'
                      AND object_id = OBJECT_ID(N'dbo.MikroTikProgramProjects'))
                    CREATE INDEX [IX_MikroTikProgramProjects_NetworkId_ScenarioKey]
                        ON [dbo].[MikroTikProgramProjects] ([NetworkId], [ScenarioKey]);

                IF NOT EXISTS (
                    SELECT 1 FROM sys.foreign_keys
                    WHERE name = N'FK_MikroTikProgramProjects_Networks_NetworkId')
                    ALTER TABLE [dbo].[MikroTikProgramProjects] WITH CHECK
                    ADD CONSTRAINT [FK_MikroTikProgramProjects_Networks_NetworkId]
                    FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.MikroTikProgramProjects', N'U') IS NOT NULL
                    DROP TABLE [dbo].[MikroTikProgramProjects];
                """);
        }
    }
}
