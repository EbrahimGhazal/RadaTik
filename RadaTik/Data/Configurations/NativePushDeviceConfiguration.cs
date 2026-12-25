using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class NativePushDeviceConfiguration : IEntityTypeConfiguration<NativePushDevice>
{
    public void Configure(EntityTypeBuilder<NativePushDevice> entity)
    {
        entity.ToTable("NativePushDevices");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
        entity.Property(e => e.Token).IsRequired().HasMaxLength(512);
        entity.Property(e => e.Platform).IsRequired().HasMaxLength(20);
        entity.Property(e => e.AppKind).IsRequired().HasMaxLength(32);
        entity.Property(e => e.UpdatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        entity.HasIndex(e => e.Token).IsUnique();
        entity.HasIndex(e => e.UserId);
        entity.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
