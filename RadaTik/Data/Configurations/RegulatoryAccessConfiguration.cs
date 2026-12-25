using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models.Regulatory;

namespace RadaTik.Data.Configurations;

public sealed class RegulatoryAccessAccountConfiguration : IEntityTypeConfiguration<RegulatoryAccessAccount>
{
    public void Configure(EntityTypeBuilder<RegulatoryAccessAccount> entity)
    {
        entity.ToTable("RegulatoryAccessAccounts");
        entity.Property(e => e.UserId).HasMaxLength(450).IsRequired();
        entity.Property(e => e.DisplayLabel).HasMaxLength(120).IsRequired();
        entity.Property(e => e.CreatedByUserId).HasMaxLength(450);
        entity.Property(e => e.Notes).HasMaxLength(500);
        entity.HasIndex(e => e.CompanyNetworkId);
        entity.HasIndex(e => e.UserId).IsUnique();
        entity.HasOne(e => e.CompanyNetwork)
            .WithMany()
            .HasForeignKey(e => e.CompanyNetworkId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class RegulatoryDisclosurePolicyConfiguration : IEntityTypeConfiguration<RegulatoryDisclosurePolicy>
{
    public void Configure(EntityTypeBuilder<RegulatoryDisclosurePolicy> entity)
    {
        entity.ToTable("RegulatoryDisclosurePolicies");
        entity.Property(e => e.UpdatedByUserId).HasMaxLength(450);
        entity.Property(e => e.SectorsScope).HasConversion<int>();
        entity.Property(e => e.ServersScope).HasConversion<int>();
        entity.Property(e => e.ClientsScope).HasConversion<int>();
        entity.Property(e => e.EmployeesScope).HasConversion<int>();
        entity.HasIndex(e => e.CompanyNetworkId).IsUnique();
        entity.HasOne(e => e.CompanyNetwork)
            .WithMany()
            .HasForeignKey(e => e.CompanyNetworkId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class RegulatoryResourceGrantConfiguration : IEntityTypeConfiguration<RegulatoryResourceGrant>
{
    public void Configure(EntityTypeBuilder<RegulatoryResourceGrant> entity)
    {
        entity.ToTable("RegulatoryResourceGrants");
        entity.Property(e => e.ResourceKey).HasMaxLength(64).IsRequired();
        entity.Property(e => e.ResourceType).HasConversion<int>();
        entity.HasIndex(e => new { e.PolicyId, e.ResourceType, e.ResourceKey }).IsUnique();
        entity.HasOne(e => e.Policy)
            .WithMany(p => p.Grants)
            .HasForeignKey(e => e.PolicyId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class RegulatoryAccessAuditLogConfiguration : IEntityTypeConfiguration<RegulatoryAccessAuditLog>
{
    public void Configure(EntityTypeBuilder<RegulatoryAccessAuditLog> entity)
    {
        entity.ToTable("RegulatoryAccessAuditLogs");
        entity.Property(e => e.UserId).HasMaxLength(450);
        entity.Property(e => e.UserName).HasMaxLength(256);
        entity.Property(e => e.Action).HasMaxLength(200).IsRequired();
        entity.Property(e => e.ResourceType).HasMaxLength(200);
        entity.Property(e => e.ResourceId).HasMaxLength(100);
        entity.Property(e => e.Path).HasMaxLength(500);
        entity.Property(e => e.Summary).HasMaxLength(1000);
        entity.HasIndex(e => e.CompanyNetworkId);
        entity.HasIndex(e => e.CreatedAtUtc);
        entity.HasIndex(e => e.UserId);
    }
}
