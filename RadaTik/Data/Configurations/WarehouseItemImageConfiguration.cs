using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models.Business;

namespace RadaTik.Data.Configurations;

public sealed class WarehouseItemImageConfiguration : IEntityTypeConfiguration<WarehouseItemImage>
{
    public void Configure(EntityTypeBuilder<WarehouseItemImage> entity)
    {
        entity.ToTable("WarehouseItemImages");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.PublicPath).HasMaxLength(260).IsRequired();
        entity.Property(e => e.OriginalFileName).HasMaxLength(180);
        entity.Property(e => e.CreatedByUserId).HasMaxLength(450);
        entity.HasIndex(e => e.CompanyNetworkId);
        entity.HasIndex(e => e.WarehouseItemId);
        entity.HasIndex(e => e.CreatedByUserId);

        entity.HasOne(e => e.CompanyNetwork)
            .WithMany()
            .HasForeignKey(e => e.CompanyNetworkId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(e => e.WarehouseItem)
            .WithMany(i => i.Images)
            .HasForeignKey(e => e.WarehouseItemId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(e => e.CreatedByUser)
            .WithMany()
            .HasForeignKey(e => e.CreatedByUserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
