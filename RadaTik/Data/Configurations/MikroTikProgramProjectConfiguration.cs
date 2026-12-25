using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class MikroTikProgramProjectConfiguration : IEntityTypeConfiguration<MikroTikProgramProject>
{
    public void Configure(EntityTypeBuilder<MikroTikProgramProject> builder)
    {
        builder.ToTable("MikroTikProgramProjects");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ScenarioKey).HasMaxLength(40).IsRequired();
        builder.Property(x => x.BoardModel).HasMaxLength(120).IsRequired();
        builder.Property(x => x.IntentJson).IsRequired();
        builder.Property(x => x.ScriptBody).IsRequired();
        builder.Property(x => x.Instructions).IsRequired();
        builder.Property(x => x.RiskFlagsJson).IsRequired();
        builder.Property(x => x.CreatedByUserId).HasMaxLength(450);
        builder.Property(x => x.TargetMode).HasConversion<byte>();
        builder.Property(x => x.WorkMode).HasConversion<byte>();
        builder.Property(x => x.Status).HasConversion<byte>();
        builder.HasIndex(x => new { x.NetworkId, x.UpdatedAtUtc });
        builder.HasIndex(x => new { x.NetworkId, x.ScenarioKey });
        builder.HasOne(x => x.Network)
            .WithMany()
            .HasForeignKey(x => x.NetworkId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
