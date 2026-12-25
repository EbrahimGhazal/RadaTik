using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261009113000_AddWarehouseItemImages")]
public partial class AddWarehouseItemImages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.WarehouseItemImages', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[WarehouseItemImages] (
                    [Id] int NOT NULL IDENTITY,
                    [CompanyNetworkId] int NOT NULL,
                    [WarehouseItemId] int NOT NULL,
                    [PublicPath] nvarchar(260) NOT NULL,
                    [OriginalFileName] nvarchar(180) NULL,
                    [SortOrder] int NOT NULL,
                    [CreatedByUserId] nvarchar(450) NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    CONSTRAINT [PK_WarehouseItemImages] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_WarehouseItemImages_Networks_CompanyNetworkId]
                        FOREIGN KEY ([CompanyNetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION,
                    CONSTRAINT [FK_WarehouseItemImages_WarehouseItems_WarehouseItemId]
                        FOREIGN KEY ([WarehouseItemId]) REFERENCES [dbo].[WarehouseItems] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_WarehouseItemImages_AspNetUsers_CreatedByUserId]
                        FOREIGN KEY ([CreatedByUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE SET NULL
                );
                CREATE INDEX [IX_WarehouseItemImages_CompanyNetworkId]
                    ON [dbo].[WarehouseItemImages] ([CompanyNetworkId]);
                CREATE INDEX [IX_WarehouseItemImages_WarehouseItemId]
                    ON [dbo].[WarehouseItemImages] ([WarehouseItemId]);
                CREATE INDEX [IX_WarehouseItemImages_CreatedByUserId]
                    ON [dbo].[WarehouseItemImages] ([CreatedByUserId]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.WarehouseItemImages', N'U') IS NOT NULL
            BEGIN
                DROP TABLE [dbo].[WarehouseItemImages];
            END
            """);
    }
}
