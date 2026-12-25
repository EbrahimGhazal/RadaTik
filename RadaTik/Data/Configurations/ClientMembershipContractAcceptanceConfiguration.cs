using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class ClientMembershipContractAcceptanceConfiguration
    : IEntityTypeConfiguration<ClientMembershipContractAcceptance>
{
    public void Configure(EntityTypeBuilder<ClientMembershipContractAcceptance> entity)
    {
        entity.ToTable("ClientMembershipContractAcceptances");
        entity.HasKey(e => e.Id);

        entity.HasIndex(e => e.ClientId).IsUnique();
        entity.HasIndex(e => e.NetworkId);
        entity.HasIndex(e => e.AcceptedAtUtc);

        entity.Property(e => e.ContractTitle).HasMaxLength(200).IsRequired();
        entity.Property(e => e.ContractBodyHtmlSnapshot).IsRequired();
        entity.Property(e => e.TemplateBodyHash).HasMaxLength(64).IsRequired();
        entity.Property(e => e.SignerFullName).HasMaxLength(200).IsRequired();
        entity.Property(e => e.SignatureDataUrl).IsRequired();
        entity.Property(e => e.AcceptedIp).HasMaxLength(64);
        entity.Property(e => e.UserAgent).HasMaxLength(512);
        entity.Property(e => e.AcceptedByUserId).HasMaxLength(450);

        entity.HasOne(e => e.Client)
            .WithMany()
            .HasForeignKey(e => e.ClientId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(e => e.Network)
            .WithMany()
            .HasForeignKey(e => e.NetworkId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
