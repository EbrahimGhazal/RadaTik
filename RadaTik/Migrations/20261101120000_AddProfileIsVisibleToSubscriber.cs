using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261101120000_AddProfileIsVisibleToSubscriber")]
public partial class AddProfileIsVisibleToSubscriber : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.Profiles', N'IsVisibleToSubscriber') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Profiles]
                ADD [IsVisibleToSubscriber] bit NOT NULL
                    CONSTRAINT [DF_Profiles_IsVisibleToSubscriber] DEFAULT (1);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.Profiles', N'IsVisibleToSubscriber') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[Profiles] DROP CONSTRAINT [DF_Profiles_IsVisibleToSubscriber];
                ALTER TABLE [dbo].[Profiles] DROP COLUMN [IsVisibleToSubscriber];
            END
            """);
    }
}
