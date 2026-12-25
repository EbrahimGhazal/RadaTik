using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class MikroTikInterfaceCatalogEntryConfiguration : IEntityTypeConfiguration<MikroTikInterfaceCatalogEntry>
{
    public void Configure(EntityTypeBuilder<MikroTikInterfaceCatalogEntry> entity)
    {
        entity.ToTable("MikroTikInterfaceCatalogEntries");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.InterfaceName).HasMaxLength(128).IsRequired();
        entity.Property(e => e.Type).HasMaxLength(64);
        entity.Property(e => e.MemberOfBridge).HasMaxLength(128);
        entity.Property(e => e.TrafficAlertEnabled).HasDefaultValue(false);
        entity.Property(e => e.UpdatedAtUtc).HasDefaultValueSql("GETUTCDATE()");
        entity.HasIndex(e => new { e.MikroTikServerId, e.TrafficAlertEnabled });

        entity.HasIndex(e => new { e.MikroTikServerId, e.InterfaceName }).IsUnique();
        entity.HasIndex(e => e.NetworkId);

        entity.HasOne(e => e.MikroTikServer)
            .WithMany()
            .HasForeignKey(e => e.MikroTikServerId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
