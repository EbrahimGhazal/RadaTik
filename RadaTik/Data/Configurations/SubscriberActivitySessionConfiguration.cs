using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class SubscriberActivitySessionConfiguration : IEntityTypeConfiguration<SubscriberActivitySession>
{
    public void Configure(EntityTypeBuilder<SubscriberActivitySession> entity)
    {
        entity.ToTable("SubscriberActivitySessions");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Channel).HasConversion<byte>();
        entity.Property(e => e.Source).HasMaxLength(32);
        entity.Property(e => e.ApplicationUserId).HasMaxLength(450);
        entity.Property(e => e.EndReason).HasMaxLength(40);
        entity.Property(e => e.IpAddress).HasMaxLength(64);
        entity.Property(e => e.UserAgent).HasMaxLength(256);

        entity.HasIndex(e => new { e.ClientId, e.Channel, e.EndedAtUtc });
        entity.HasIndex(e => new { e.Channel, e.EndedAtUtc });
        entity.HasIndex(e => e.StartedAtUtc);

        entity.HasOne(e => e.Client)
            .WithMany()
            .HasForeignKey(e => e.ClientId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(e => e.MikroTikServer)
            .WithMany()
            .HasForeignKey(e => e.MikroTikServerId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
