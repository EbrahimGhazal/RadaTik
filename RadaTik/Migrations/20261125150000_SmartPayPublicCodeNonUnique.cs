using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261125150000_SmartPayPublicCodeNonUnique")]
public partial class SmartPayPublicCodeNonUnique : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ClientPaymentIntents_PublicCode' AND object_id = OBJECT_ID(N'dbo.ClientPaymentIntents'))
            BEGIN
                DROP INDEX [IX_ClientPaymentIntents_PublicCode] ON [dbo].[ClientPaymentIntents];
            END

            IF OBJECT_ID(N'dbo.ClientPaymentIntents', N'U') IS NOT NULL
               AND NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_ClientPaymentIntents_PublicCode'
                      AND object_id = OBJECT_ID(N'dbo.ClientPaymentIntents'))
            BEGIN
                CREATE INDEX [IX_ClientPaymentIntents_PublicCode]
                    ON [dbo].[ClientPaymentIntents] ([PublicCode]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ClientPaymentIntents_PublicCode' AND object_id = OBJECT_ID(N'dbo.ClientPaymentIntents'))
            BEGIN
                DROP INDEX [IX_ClientPaymentIntents_PublicCode] ON [dbo].[ClientPaymentIntents];
            END

            IF OBJECT_ID(N'dbo.ClientPaymentIntents', N'U') IS NOT NULL
            BEGIN
                CREATE UNIQUE INDEX [IX_ClientPaymentIntents_PublicCode]
                    ON [dbo].[ClientPaymentIntents] ([PublicCode]);
            END
            """);
    }
}
