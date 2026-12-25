using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class ClientMonthlyDownloadUsageConfiguration : IEntityTypeConfiguration<ClientMonthlyDownloadUsage>
{
    public void Configure(EntityTypeBuilder<ClientMonthlyDownloadUsage> entity)
    {
        entity.HasKey(e => e.Id);
        entity.HasIndex(e => new { e.ClientId, e.MonthKey }).IsUnique();
        entity.HasIndex(e => e.MonthKey);

        entity.Property(e => e.MonthKey).HasMaxLength(7).IsRequired();

        entity.HasOne(e => e.Client)
            .WithMany()
            .HasForeignKey(e => e.ClientId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
