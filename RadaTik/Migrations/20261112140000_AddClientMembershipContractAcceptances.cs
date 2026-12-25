using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261112140000_AddClientMembershipContractAcceptances")]
public partial class AddClientMembershipContractAcceptances : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ClientMembershipContractAcceptances', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[ClientMembershipContractAcceptances] (
                    [Id] bigint NOT NULL IDENTITY(1,1),
                    [ClientId] int NOT NULL,
                    [NetworkId] int NOT NULL,
                    [ContractTitle] nvarchar(200) NOT NULL,
                    [ContractBodyHtmlSnapshot] nvarchar(max) NOT NULL,
                    [TemplateBodyHash] nvarchar(64) NOT NULL,
                    [SignerFullName] nvarchar(200) NOT NULL,
                    [SignatureDataUrl] nvarchar(max) NOT NULL,
                    [AcceptedAtUtc] datetime2 NOT NULL,
                    [AcceptedIp] nvarchar(64) NULL,
                    [UserAgent] nvarchar(512) NULL,
                    [AcceptedByUserId] nvarchar(450) NULL,
                    CONSTRAINT [PK_ClientMembershipContractAcceptances] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_ClientMembershipContractAcceptances_Clients_ClientId]
                        FOREIGN KEY ([ClientId]) REFERENCES [dbo].[Clients] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_ClientMembershipContractAcceptances_Networks_NetworkId]
                        FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]) ON DELETE NO ACTION
                );

                CREATE UNIQUE INDEX [IX_ClientMembershipContractAcceptances_ClientId]
                    ON [dbo].[ClientMembershipContractAcceptances] ([ClientId]);

                CREATE INDEX [IX_ClientMembershipContractAcceptances_NetworkId]
                    ON [dbo].[ClientMembershipContractAcceptances] ([NetworkId]);

                CREATE INDEX [IX_ClientMembershipContractAcceptances_AcceptedAtUtc]
                    ON [dbo].[ClientMembershipContractAcceptances] ([AcceptedAtUtc]);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF OBJECT_ID(N'dbo.ClientMembershipContractAcceptances', N'U') IS NOT NULL
            BEGIN
                DROP TABLE [dbo].[ClientMembershipContractAcceptances];
            END
            """);
    }
}
