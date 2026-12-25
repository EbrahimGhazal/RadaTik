using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261126190000_AddOverdueRenewalPolicy")]
public partial class AddOverdueRenewalPolicy : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanySettings', N'OverdueRenewalPolicy') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CompanySettings]
                    ADD [OverdueRenewalPolicy] int NOT NULL
                        CONSTRAINT [DF_CompanySettings_OverdueRenewalPolicy] DEFAULT (2);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanySettings', N'OverdueRenewalPolicy') IS NOT NULL
            BEGIN
                DECLARE @df sysname;
                SELECT @df = dc.name
                FROM sys.default_constraints dc
                INNER JOIN sys.columns c ON c.default_object_id = dc.object_id
                INNER JOIN sys.tables t ON t.object_id = c.object_id
                WHERE t.name = N'CompanySettings' AND c.name = N'OverdueRenewalPolicy';
                IF @df IS NOT NULL EXEC(N'ALTER TABLE [dbo].[CompanySettings] DROP CONSTRAINT [' + @df + N']');
                ALTER TABLE [dbo].[CompanySettings] DROP COLUMN [OverdueRenewalPolicy];
            END
            """);
    }
}
