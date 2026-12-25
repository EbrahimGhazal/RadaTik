using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261024203000_AddCustomerServiceAiPersonaVoice")]
public partial class AddCustomerServiceAiPersonaVoice : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'AiGender') IS NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    ADD [AiGender] tinyint NOT NULL CONSTRAINT [DF_CsSet_AiGender] DEFAULT (1),
                        [AiWhatsAppFromNumber] nvarchar(32) NULL,
                        [AiVoiceRepliesEnabled] bit NOT NULL CONSTRAINT [DF_CsSet_AiVoice] DEFAULT (0);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'AiGender') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_AiGender];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_AiVoice];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    DROP COLUMN [AiGender], [AiWhatsAppFromNumber], [AiVoiceRepliesEnabled];
            END
            """);
    }
}
