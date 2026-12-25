using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261029180000_AddCsAiRolesVoiceChat")]
public partial class AddCsAiRolesVoiceChat : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'AiVoiceChatEnabled') IS NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    ADD [AiVoiceChatEnabled] bit NOT NULL
                        CONSTRAINT [DF_CsSet_VoiceChat] DEFAULT (0);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'AiVoiceChatEnabled') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    DROP CONSTRAINT [DF_CsSet_VoiceChat];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    DROP COLUMN [AiVoiceChatEnabled];
            END
            """);
    }
}
