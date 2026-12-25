using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261221160000_AddNativePushDevices")]
public partial class AddNativePushDevices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.NativePushDevices', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[NativePushDevices] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [UserId] nvarchar(450) NOT NULL,
                    [Token] nvarchar(512) NOT NULL,
                    [Platform] nvarchar(20) NOT NULL,
                    [AppKind] nvarchar(32) NOT NULL,
                    [UpdatedAtUtc] datetime2 NOT NULL CONSTRAINT [DF_NativePushDevices_UpdatedAtUtc] DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT [PK_NativePushDevices] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_NativePushDevices_AspNetUsers_UserId]
                        FOREIGN KEY ([UserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX [IX_NativePushDevices_Token] ON [dbo].[NativePushDevices] ([Token]);
                CREATE INDEX [IX_NativePushDevices_UserId] ON [dbo].[NativePushDevices] ([UserId]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.NativePushDevices', N'U') IS NOT NULL
            BEGIN
                DROP TABLE [dbo].[NativePushDevices];
            END
            """);
    }
}
