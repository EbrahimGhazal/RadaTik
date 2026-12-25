using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261101123000_AddClientTemporarySpeedSchedules")]
public partial class AddClientTemporarySpeedSchedules : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ClientTemporarySpeedSchedules', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ClientTemporarySpeedSchedules] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [ClientId] int NOT NULL,
                    [NetworkId] int NOT NULL,
                    [OriginalProfileId] int NOT NULL,
                    [TemporaryProfileId] int NOT NULL,
                    [StartsAt] datetime2 NOT NULL,
                    [EndsAt] datetime2 NOT NULL,
                    [Status] int NOT NULL CONSTRAINT [DF_ClientTempSpeed_Status] DEFAULT (0),
                    [CreatedByUserId] nvarchar(450) NULL,
                    [Notes] nvarchar(500) NULL,
                    [CompletedAt] datetime2 NULL,
                    [LastError] nvarchar(1000) NULL,
                    CONSTRAINT [PK_ClientTemporarySpeedSchedules] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ClientTempSpeed_Clients] FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_ClientTempSpeed_OrigProfile] FOREIGN KEY ([OriginalProfileId]) REFERENCES [dbo].[Profiles] ([Id]),
                    CONSTRAINT [FK_ClientTempSpeed_TempProfile] FOREIGN KEY ([TemporaryProfileId]) REFERENCES [dbo].[Profiles] ([Id])
                );

                CREATE NONCLUSTERED INDEX [IX_ClientTempSpeed_Status_EndsAt]
                    ON [dbo].[ClientTemporarySpeedSchedules] ([Status], [EndsAt]);

                CREATE NONCLUSTERED INDEX [IX_ClientTempSpeed_Client_Status]
                    ON [dbo].[ClientTemporarySpeedSchedules] ([ClientId], [Status]);

                CREATE NONCLUSTERED INDEX [IX_ClientTempSpeed_Network_Status]
                    ON [dbo].[ClientTemporarySpeedSchedules] ([NetworkId], [Status]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ClientTemporarySpeedSchedules', N'U') IS NOT NULL
            BEGIN
                DROP TABLE [dbo].[ClientTemporarySpeedSchedules];
            END
            """);
    }
}
