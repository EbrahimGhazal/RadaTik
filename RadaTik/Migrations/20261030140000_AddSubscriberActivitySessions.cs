using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261030140000_AddSubscriberActivitySessions")]
public partial class AddSubscriberActivitySessions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.SubscriberActivitySessions', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[SubscriberActivitySessions] (
                    [Id] bigint NOT NULL IDENTITY(1,1),
                    [ClientId] int NOT NULL,
                    [Channel] tinyint NOT NULL,
                    [StartedAtUtc] datetime2 NOT NULL,
                    [EndedAtUtc] datetime2 NULL,
                    [Source] nvarchar(32) NULL,
                    [ApplicationUserId] nvarchar(450) NULL,
                    [MikroTikServerId] int NULL,
                    [EndReason] nvarchar(40) NULL,
                    [IpAddress] nvarchar(64) NULL,
                    [UserAgent] nvarchar(256) NULL,
                    CONSTRAINT [PK_SubscriberActivitySessions] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_SubscriberActivitySessions_Clients_ClientId]
                        FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_SubscriberActivitySessions_MikroTikServers_MikroTikServerId]
                        FOREIGN KEY ([MikroTikServerId]) REFERENCES [dbo].[MikroTikServers] ([Id]) ON DELETE SET NULL
                );

                CREATE INDEX [IX_SubscriberActivitySessions_ClientId_Channel_EndedAtUtc]
                    ON [dbo].[SubscriberActivitySessions] ([ClientId], [Channel], [EndedAtUtc]);

                CREATE INDEX [IX_SubscriberActivitySessions_Channel_EndedAtUtc]
                    ON [dbo].[SubscriberActivitySessions] ([Channel], [EndedAtUtc]);

                CREATE INDEX [IX_SubscriberActivitySessions_StartedAtUtc]
                    ON [dbo].[SubscriberActivitySessions] ([StartedAtUtc]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.SubscriberActivitySessions', N'U') IS NOT NULL
            BEGIN
                DROP TABLE [dbo].[SubscriberActivitySessions];
            END
            """);
    }
}
