using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261102190000_AddClientRecurringSpeedSchedules")]
public partial class AddClientRecurringSpeedSchedules : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ClientRecurringSpeedSchedules', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ClientRecurringSpeedSchedules] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [ClientId] int NOT NULL,
                    [NetworkId] int NOT NULL,
                    [OriginalProfileId] int NOT NULL,
                    [ScheduledProfileId] int NOT NULL,
                    [DaysOfWeekMask] int NOT NULL CONSTRAINT [DF_ClientRecurringSpeed_Days] DEFAULT (0),
                    [WindowStart] time NOT NULL,
                    [WindowEnd] time NOT NULL,
                    [ValidFrom] datetime2 NOT NULL,
                    [ValidTo] datetime2 NOT NULL,
                    [Status] int NOT NULL CONSTRAINT [DF_ClientRecurringSpeed_Status] DEFAULT (0),
                    [IsCurrentlyApplied] bit NOT NULL CONSTRAINT [DF_ClientRecurringSpeed_Applied] DEFAULT (0),
                    [LastAppliedAt] datetime2 NULL,
                    [LastRevertedAt] datetime2 NULL,
                    [CreatedByUserId] nvarchar(450) NULL,
                    [Notes] nvarchar(500) NULL,
                    [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_ClientRecurringSpeed_CreatedAt] DEFAULT (SYSUTCDATETIME()),
                    [CompletedAt] datetime2 NULL,
                    [LastError] nvarchar(1000) NULL,
                    CONSTRAINT [PK_ClientRecurringSpeedSchedules] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ClientRecurringSpeed_Clients] FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_ClientRecurringSpeed_OrigProfile] FOREIGN KEY ([OriginalProfileId]) REFERENCES [dbo].[Profiles] ([Id]),
                    CONSTRAINT [FK_ClientRecurringSpeed_SchedProfile] FOREIGN KEY ([ScheduledProfileId]) REFERENCES [dbo].[Profiles] ([Id])
                );

                CREATE NONCLUSTERED INDEX [IX_ClientRecurringSpeed_Status_Valid]
                    ON [dbo].[ClientRecurringSpeedSchedules] ([Status], [ValidFrom], [ValidTo]);

                CREATE NONCLUSTERED INDEX [IX_ClientRecurringSpeed_Client_Status]
                    ON [dbo].[ClientRecurringSpeedSchedules] ([ClientId], [Status]);

                CREATE NONCLUSTERED INDEX [IX_ClientRecurringSpeed_Network_Status]
                    ON [dbo].[ClientRecurringSpeedSchedules] ([NetworkId], [Status]);

                CREATE NONCLUSTERED INDEX [IX_ClientRecurringSpeed_Applied]
                    ON [dbo].[ClientRecurringSpeedSchedules] ([Status], [IsCurrentlyApplied]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ClientRecurringSpeedSchedules', N'U') IS NOT NULL
            BEGIN
                DROP TABLE [dbo].[ClientRecurringSpeedSchedules];
            END
            """);
    }
}
