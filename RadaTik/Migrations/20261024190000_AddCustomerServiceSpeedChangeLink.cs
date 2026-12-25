using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261024190000_AddCustomerServiceSpeedChangeLink")]
public partial class AddCustomerServiceSpeedChangeLink : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'LinkedSpeedChangeRequestId') IS NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations]
                    ADD [LinkedSpeedChangeRequestId] int NULL;

                ALTER TABLE [dbo].[CustomerServiceConversations]
                    ADD CONSTRAINT [FK_CsConv_SpeedChange]
                    FOREIGN KEY ([LinkedSpeedChangeRequestId]) REFERENCES [dbo].[SpeedChangeRequests] ([Id]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CustomerServiceConversations', N'LinkedSpeedChangeRequestId') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP CONSTRAINT [FK_CsConv_SpeedChange];
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP COLUMN [LinkedSpeedChangeRequestId];
            END
            """);
    }
}
