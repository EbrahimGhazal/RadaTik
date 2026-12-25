using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class MikroTikSyncOutboxItemConfiguration : IEntityTypeConfiguration<MikroTikSyncOutboxItem>
{
    public void Configure(EntityTypeBuilder<MikroTikSyncOutboxItem> builder)
    {
        builder.ToTable("MikroTikSyncOutbox");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EntityType).HasMaxLength(32).IsRequired();
        builder.Property(x => x.UserName).HasMaxLength(128);
        builder.Property(x => x.ProfileName).HasMaxLength(128);
        builder.Property(x => x.LastError).HasMaxLength(1000);
        builder.Property(x => x.Action).HasConversion<int>();
        builder.Property(x => x.Status).HasConversion<int>();
        builder.HasIndex(x => new { x.Status, x.AvailableAtUtc, x.Id });
        builder.HasIndex(x => new { x.EntityType, x.EntityId });
    }
}
