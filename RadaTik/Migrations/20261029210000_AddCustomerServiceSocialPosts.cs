using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261029210000_AddCustomerServiceSocialPosts")]
public partial class AddCustomerServiceSocialPosts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceSocialPosts', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[CustomerServiceSocialPosts] (
                    [Id] int NOT NULL IDENTITY(1,1),
                    [NetworkId] int NOT NULL,
                    [CreatedByAiAgentId] int NULL,
                    [ConversationId] int NULL,
                    [Platform] tinyint NOT NULL CONSTRAINT [DF_CsSocial_Platform] DEFAULT (0),
                    [Format] tinyint NOT NULL CONSTRAINT [DF_CsSocial_Format] DEFAULT (0),
                    [Theme] tinyint NOT NULL CONSTRAINT [DF_CsSocial_Theme] DEFAULT (0),
                    [HeadlineOnImage] nvarchar(500) NOT NULL,
                    [Caption] nvarchar(2000) NOT NULL,
                    [Hashtags] nvarchar(500) NULL,
                    [ImageRelativePath] nvarchar(500) NOT NULL,
                    [Status] tinyint NOT NULL CONSTRAINT [DF_CsSocial_Status] DEFAULT (0),
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [ReadyAtUtc] datetime2 NULL,
                    CONSTRAINT [PK_CustomerServiceSocialPosts] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_CsSocial_Network] FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_CsSocial_AiAgent] FOREIGN KEY ([CreatedByAiAgentId]) REFERENCES [dbo].[NetworkCustomerServiceAiAgents] ([Id]),
                    CONSTRAINT [FK_CsSocial_Conversation] FOREIGN KEY ([ConversationId]) REFERENCES [dbo].[CustomerServiceConversations] ([Id])
                );
                CREATE INDEX [IX_CsSocial_Network_Status] ON [dbo].[CustomerServiceSocialPosts] ([NetworkId], [Status], [CreatedAtUtc] DESC);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.CustomerServiceSocialPosts', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerServiceSocialPosts];
            """);
    }
}
