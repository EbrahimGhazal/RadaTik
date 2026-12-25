using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class ClientDailyDownloadUsageConfiguration : IEntityTypeConfiguration<ClientDailyDownloadUsage>
{
    public void Configure(EntityTypeBuilder<ClientDailyDownloadUsage> entity)
    {
        entity.HasKey(e => e.Id);
        entity.HasIndex(e => new { e.ClientId, e.DayKey }).IsUnique();
        entity.HasIndex(e => e.DayKey);

        entity.Property(e => e.DayKey).HasMaxLength(10).IsRequired();

        entity.HasOne(e => e.Client)
            .WithMany()
            .HasForeignKey(e => e.ClientId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
