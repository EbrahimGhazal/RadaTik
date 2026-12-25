using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models.Business;

namespace RadaTik.Data.Configurations;

public sealed class CompanySettingsConfiguration : IEntityTypeConfiguration<CompanySettings>
{
    public void Configure(EntityTypeBuilder<CompanySettings> entity)
    {
        entity.ToTable("CompanySettings");
        entity.HasKey(e => e.Id);
        entity.HasIndex(e => e.CompanyNetworkId).IsUnique();
        entity.Property(e => e.DistributionFeePercent).HasPrecision(9, 4);
        entity.Property(e => e.UpdatedByUserId).HasMaxLength(450);

        entity.HasOne(e => e.CompanyNetwork)
            .WithMany()
            .HasForeignKey(e => e.CompanyNetworkId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(e => e.UpdatedByUser)
            .WithMany()
            .HasForeignKey(e => e.UpdatedByUserId)
            .OnDelete(DeleteBehavior.NoAction);

        // Partners are keyed by CompanyNetworkId (not CompanySettingsId).
        // Do not invent a shadow FK on CompanyPartners.
    }
}

public sealed class CompanyPartnerConfiguration : IEntityTypeConfiguration<CompanyPartner>
{
    public void Configure(EntityTypeBuilder<CompanyPartner> entity)
    {
        entity.ToTable("CompanyPartners");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.UserId).HasMaxLength(450);
        entity.Property(e => e.DisplayName).HasMaxLength(150);
        entity.Property(e => e.SharePercent).HasPrecision(9, 4);
        entity.HasIndex(e => e.CompanyNetworkId);
        entity.HasIndex(e => new { e.CompanyNetworkId, e.UserId }).IsUnique();

        entity.HasOne(e => e.CompanyNetwork)
            .WithMany()
            .HasForeignKey(e => e.CompanyNetworkId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CompanyZakatPolicyConfiguration : IEntityTypeConfiguration<CompanyZakatPolicy>
{
    public void Configure(EntityTypeBuilder<CompanyZakatPolicy> entity)
    {
        entity.ToTable("CompanyZakatPolicies");
        entity.HasKey(e => e.Id);
        entity.HasIndex(e => e.CompanyNetworkId).IsUnique();
        entity.Property(e => e.AmountOrRate).HasPrecision(18, 4);
        entity.Property(e => e.AmountOrRateSyp).HasPrecision(18, 4);
        entity.Property(e => e.AmountOrRateUsd).HasPrecision(18, 4);

        entity.HasOne(e => e.CompanyNetwork)
            .WithMany()
            .HasForeignKey(e => e.CompanyNetworkId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CompanySettingsChangeRequestConfiguration : IEntityTypeConfiguration<CompanySettingsChangeRequest>
{
    public void Configure(EntityTypeBuilder<CompanySettingsChangeRequest> entity)
    {
        entity.ToTable("CompanySettingsChangeRequests");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.RequestedByUserId).HasMaxLength(450);
        entity.Property(e => e.Summary).HasMaxLength(500);
        entity.Property(e => e.PayloadJson).IsRequired();
        entity.HasIndex(e => new { e.CompanyNetworkId, e.Status });

        entity.HasOne(e => e.CompanyNetwork)
            .WithMany()
            .HasForeignKey(e => e.CompanyNetworkId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(e => e.RequestedByUser)
            .WithMany()
            .HasForeignKey(e => e.RequestedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CompanySettingsChangeApprovalConfiguration : IEntityTypeConfiguration<CompanySettingsChangeApproval>
{
    public void Configure(EntityTypeBuilder<CompanySettingsChangeApproval> entity)
    {
        entity.ToTable("CompanySettingsChangeApprovals");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.PartnerUserId).HasMaxLength(450);
        entity.Property(e => e.Note).HasMaxLength(500);
        entity.HasIndex(e => new { e.ChangeRequestId, e.PartnerUserId }).IsUnique();
        entity.HasIndex(e => e.CompanyNetworkId);

        entity.HasOne(e => e.ChangeRequest)
            .WithMany(r => r.Approvals)
            .HasForeignKey(e => e.ChangeRequestId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(e => e.CompanyNetwork)
            .WithMany()
            .HasForeignKey(e => e.CompanyNetworkId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(e => e.PartnerUser)
            .WithMany()
            .HasForeignKey(e => e.PartnerUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
