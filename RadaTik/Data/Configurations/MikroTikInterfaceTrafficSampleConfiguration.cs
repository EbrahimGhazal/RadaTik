using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class MikroTikInterfaceTrafficSampleConfiguration : IEntityTypeConfiguration<MikroTikInterfaceTrafficSample>
{
    public void Configure(EntityTypeBuilder<MikroTikInterfaceTrafficSample> entity)
    {
        entity.ToTable("MikroTikInterfaceTrafficSamples");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.InterfaceName).HasMaxLength(128).IsRequired();
        entity.Property(e => e.CapturedAtUtc).HasDefaultValueSql("GETUTCDATE()");

        entity.HasIndex(e => new { e.MikroTikServerId, e.InterfaceName, e.CapturedAtUtc });
        entity.HasIndex(e => new { e.MikroTikServerId, e.CapturedAtUtc });
        entity.HasIndex(e => new { e.NetworkId, e.CapturedAtUtc });

        entity.HasOne(e => e.MikroTikServer)
            .WithMany()
            .HasForeignKey(e => e.MikroTikServerId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(e => e.Network)
            .WithMany()
            .HasForeignKey(e => e.NetworkId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
