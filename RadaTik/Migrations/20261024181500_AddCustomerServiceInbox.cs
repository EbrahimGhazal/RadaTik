using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261024181500_AddCustomerServiceInbox")]
public partial class AddCustomerServiceInbox : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceConversations', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CustomerServiceConversations] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [NetworkId] int NOT NULL,
                    [ClientId] int NULL,
                    [CreatedByUserId] nvarchar(450) NOT NULL,
                    [AssignedToUserId] nvarchar(450) NULL,
                    [Status] int NOT NULL CONSTRAINT [DF_CsConv_Status] DEFAULT (0),
                    [Subject] nvarchar(200) NULL,
                    [ContactPhone] nvarchar(40) NULL,
                    [LinkedMaintenanceRequestId] int NULL,
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [UpdatedAtUtc] datetime2 NOT NULL,
                    [ClosedAtUtc] datetime2 NULL,
                    CONSTRAINT [PK_CustomerServiceConversations] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsConv_Networks] FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]),
                    CONSTRAINT [FK_CsConv_Clients] FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id]),
                    CONSTRAINT [FK_CsConv_CreatedBy] FOREIGN KEY ([CreatedByUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]),
                    CONSTRAINT [FK_CsConv_AssignedTo] FOREIGN KEY ([AssignedToUserId]) REFERENCES [dbo].[AspNetUsers] ([Id]),
                    CONSTRAINT [FK_CsConv_Maintenance] FOREIGN KEY ([LinkedMaintenanceRequestId]) REFERENCES [dbo].[MaintenanceRequests] ([Id])
                );

                CREATE INDEX [IX_CsConv_Network_Status_Updated]
                    ON [dbo].[CustomerServiceConversations] ([NetworkId], [Status], [UpdatedAtUtc] DESC);

                CREATE INDEX [IX_CsConv_Client]
                    ON [dbo].[CustomerServiceConversations] ([ClientId]);
            END

            IF OBJECT_ID(N'dbo.CustomerServiceMessages', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CustomerServiceMessages] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [ConversationId] int NOT NULL,
                    [Author] int NOT NULL,
                    [AuthorUserId] nvarchar(450) NULL,
                    [Body] nvarchar(4000) NOT NULL,
                    [SuggestedAction] nvarchar(40) NULL,
                    [CreatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_CustomerServiceMessages] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsMsg_Conversation] FOREIGN KEY ([ConversationId])
                        REFERENCES [dbo].[CustomerServiceConversations] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_CsMsg_Author] FOREIGN KEY ([AuthorUserId]) REFERENCES [dbo].[AspNetUsers] ([Id])
                );

                CREATE INDEX [IX_CsMsg_Conversation_Created]
                    ON [dbo].[CustomerServiceMessages] ([ConversationId], [CreatedAtUtc]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceMessages', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerServiceMessages];

            IF OBJECT_ID(N'dbo.CustomerServiceConversations', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerServiceConversations];
            """);
    }
}
