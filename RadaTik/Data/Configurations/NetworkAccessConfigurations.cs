using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models.NetworkAccess;

namespace RadaTik.Data.Configurations;

public sealed class IpamSubnetConfiguration : IEntityTypeConfiguration<IpamSubnet>
{
    public void Configure(EntityTypeBuilder<IpamSubnet> entity)
    {
        entity.ToTable("IpamSubnets");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Name).IsRequired().HasMaxLength(80);
        entity.Property(e => e.Cidr).IsRequired().HasMaxLength(32);
        entity.Property(e => e.Gateway).HasMaxLength(45);
        entity.Property(e => e.Notes).HasMaxLength(400);
        entity.HasIndex(e => new { e.NetworkId, e.Cidr }).IsUnique();
        entity.HasMany(e => e.Allocations)
            .WithOne(e => e.Subnet)
            .HasForeignKey(e => e.SubnetId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class IpamAllocationConfiguration : IEntityTypeConfiguration<IpamAllocation>
{
    public void Configure(EntityTypeBuilder<IpamAllocation> entity)
    {
        entity.ToTable("IpamAllocations");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Address).IsRequired().HasMaxLength(45);
        entity.Property(e => e.Label).IsRequired().HasMaxLength(120);
        entity.Property(e => e.Notes).HasMaxLength(400);
        entity.HasIndex(e => new { e.SubnetId, e.Address }).IsUnique();
        entity.HasIndex(e => e.NetworkId);
        entity.HasOne(e => e.Client)
            .WithMany()
            .HasForeignKey(e => e.ClientId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class RadiusEndpointConfiguration : IEntityTypeConfiguration<RadiusEndpoint>
{
    public void Configure(EntityTypeBuilder<RadiusEndpoint> entity)
    {
        entity.ToTable("RadiusEndpoints");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Name).IsRequired().HasMaxLength(80);
        entity.Property(e => e.Host).IsRequired().HasMaxLength(200);
        entity.Property(e => e.SecretProtected).HasMaxLength(800);
        entity.Property(e => e.Notes).HasMaxLength(400);
        entity.HasIndex(e => e.NetworkId);
    }
}
