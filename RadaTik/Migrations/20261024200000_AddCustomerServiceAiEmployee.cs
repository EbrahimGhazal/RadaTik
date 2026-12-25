using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261024200000_AddCustomerServiceAiEmployee")]
public partial class AddCustomerServiceAiEmployee : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'AiEmployeeEnabled') IS NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    ADD [AiEmployeeEnabled] bit NOT NULL CONSTRAINT [DF_CsSet_AiEnabled] DEFAULT (0),
                        [AiAutoReplyOnChannels] bit NOT NULL CONSTRAINT [DF_CsSet_AiAuto] DEFAULT (1),
                        [AiDisplayName] nvarchar(80) NULL,
                        [AiApiKey] nvarchar(256) NULL,
                        [AiApiBaseUrl] nvarchar(300) NULL,
                        [AiModel] nvarchar(80) NULL;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'AiEmployeeEnabled') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_AiEnabled];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_AiAuto];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    DROP COLUMN [AiEmployeeEnabled], [AiAutoReplyOnChannels], [AiDisplayName],
                                 [AiApiKey], [AiApiBaseUrl], [AiModel];
            END
            """);
    }
}
