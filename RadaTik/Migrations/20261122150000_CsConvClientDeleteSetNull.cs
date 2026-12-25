using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

/// <summary>
/// عند حذف مشترك: اجعل ClientId في محادثات خدمة العملاء NULL بدل منع الحذف (FK_CsConv_Clients).
/// </summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261122150000_CsConvClientDeleteSetNull")]
public partial class CsConvClientDeleteSetNull : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CsConv_Clients')
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP CONSTRAINT [FK_CsConv_Clients];
            END

            IF OBJECT_ID(N'dbo.CustomerServiceConversations', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.CustomerServiceConversations', N'ClientId') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CsConv_Clients')
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations] WITH CHECK
                ADD CONSTRAINT [FK_CsConv_Clients]
                    FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id])
                    ON DELETE SET NULL;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CsConv_Clients')
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations] DROP CONSTRAINT [FK_CsConv_Clients];
            END

            IF OBJECT_ID(N'dbo.CustomerServiceConversations', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.CustomerServiceConversations', N'ClientId') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CsConv_Clients')
            BEGIN
                ALTER TABLE [dbo].[CustomerServiceConversations] WITH CHECK
                ADD CONSTRAINT [FK_CsConv_Clients]
                    FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id]);
            END
            """);
    }
}
