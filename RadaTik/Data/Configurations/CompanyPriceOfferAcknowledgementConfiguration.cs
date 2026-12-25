using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class CompanyPriceOfferAcknowledgementConfiguration
    : IEntityTypeConfiguration<CompanyPriceOfferAcknowledgement>
{
    public void Configure(EntityTypeBuilder<CompanyPriceOfferAcknowledgement> entity)
    {
        entity.ToTable("CompanyPriceOfferAcknowledgements");
        entity.Property(e => e.ConfirmedByUserId).HasMaxLength(200);
        entity.Property(e => e.JoinPaymentReference).HasMaxLength(80);
        entity.Property(e => e.LastActivationError).HasMaxLength(500);
        entity.Property(e => e.JoinFinanceStatus).HasConversion<byte>();
        entity.Property(e => e.QuotedAmountDue).HasPrecision(18, 2);
        entity.Property(e => e.QuotedCurrency).HasConversion<int?>();
        entity.HasIndex(e => new { e.OfferId, e.ClientId }).IsUnique();
        entity.HasIndex(e => new { e.ClientId, e.Confirmed });
        entity.HasIndex(e => new { e.JoinFinanceStatus, e.ScheduledActivateOn, e.JoinedAtUtc });
        entity.HasIndex(e => e.JoinPaymentReference);
        entity.HasOne(e => e.Offer)
            .WithMany()
            .HasForeignKey(e => e.OfferId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasOne(e => e.Client)
            .WithMany()
            .HasForeignKey(e => e.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
