using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class CompanyPriceOfferConfiguration : IEntityTypeConfiguration<CompanyPriceOffer>
{
    public void Configure(EntityTypeBuilder<CompanyPriceOffer> entity)
    {
        entity.ToTable("CompanyPriceOffers");
        entity.Property(e => e.Title).HasMaxLength(120).IsRequired();
        entity.Property(e => e.SocialTopic).HasMaxLength(160);
        entity.Property(e => e.SocialDetail).HasMaxLength(400);
        entity.Property(e => e.Reason).HasMaxLength(200);
        entity.Property(e => e.ImagePath).HasMaxLength(500);
        entity.Property(e => e.ClientIdsJson).HasMaxLength(4000);
        entity.Property(e => e.ProfileIdsJson).HasMaxLength(2000);
        entity.Property(e => e.PreviousProfilePricesJson).HasColumnType("nvarchar(max)");
        entity.Property(e => e.ResultSummary).HasMaxLength(1000);
        entity.Property(e => e.CreatedByUserId).HasMaxLength(450).IsRequired();
        entity.Property(e => e.CreatedByDisplayName).HasMaxLength(120);
        entity.Property(e => e.Scenario).HasConversion<int>();
        entity.Property(e => e.Status).HasConversion<int>();
        entity.Property(e => e.ActionMode).HasConversion<int>();
        entity.Property(e => e.DiscountPercent).HasPrecision(9, 2);
        entity.Property(e => e.FixedAmountSyp).HasPrecision(18, 2);
        entity.Property(e => e.UnifiedPriceSyp).HasPrecision(18, 2);
        entity.HasIndex(e => new { e.CompanyNetworkId, e.Status, e.CreatedAtUtc });
        entity.HasIndex(e => new { e.CompanyNetworkId, e.Scenario });
        entity.HasOne(e => e.CompanyNetwork)
            .WithMany()
            .HasForeignKey(e => e.CompanyNetworkId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
