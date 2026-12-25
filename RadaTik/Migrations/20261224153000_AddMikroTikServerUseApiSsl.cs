using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RadaTik.Migrations;

/// <inheritdoc />
public partial class AddMikroTikServerUseApiSsl : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.MikroTikServers', N'UseApiSsl') IS NULL
                ALTER TABLE [dbo].[MikroTikServers] ADD [UseApiSsl] bit NOT NULL
                    CONSTRAINT [DF_MikroTikServers_UseApiSsl] DEFAULT (0);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.MikroTikServers', N'UseApiSsl') IS NOT NULL
            BEGIN
                DECLARE @df sysname;
                SELECT @df = dc.name
                FROM sys.default_constraints dc
                INNER JOIN sys.columns c ON c.default_object_id = dc.object_id
                WHERE dc.parent_object_id = OBJECT_ID(N'dbo.MikroTikServers')
                  AND c.name = N'UseApiSsl';
                IF @df IS NOT NULL
                    EXEC(N'ALTER TABLE [dbo].[MikroTikServers] DROP CONSTRAINT [' + @df + N']');
                ALTER TABLE [dbo].[MikroTikServers] DROP COLUMN [UseApiSsl];
            END
            """);
    }
}
