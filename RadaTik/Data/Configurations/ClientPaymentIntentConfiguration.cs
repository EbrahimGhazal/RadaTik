using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class ClientPaymentIntentConfiguration : IEntityTypeConfiguration<ClientPaymentIntent>
{
    public void Configure(EntityTypeBuilder<ClientPaymentIntent> entity)
    {
        entity.ToTable("ClientPaymentIntents");
        entity.HasKey(e => e.Id);

        entity.Property(e => e.PublicCode).HasMaxLength(32).IsRequired();
        entity.Property(e => e.ExpectedAmount).HasColumnType("decimal(18,2)");
        entity.Property(e => e.ConfirmedAmount).HasColumnType("decimal(18,2)");
        entity.Property(e => e.AllocatedToSubscription).HasColumnType("decimal(18,2)");
        entity.Property(e => e.AllocatedToWallet).HasColumnType("decimal(18,2)");
        entity.Property(e => e.RenewalNet).HasColumnType("decimal(18,2)");
        entity.Property(e => e.PlatformFee).HasColumnType("decimal(18,2)");
        entity.Property(e => e.CyclePrice).HasColumnType("decimal(18,2)");
        entity.Property(e => e.ProviderTxnId).HasMaxLength(120);
        entity.Property(e => e.ReceiptImagePath).HasMaxLength(500);
        entity.Property(e => e.PayerNote).HasMaxLength(500);
        entity.Property(e => e.IdempotencyKey).HasMaxLength(64).IsRequired();
        entity.Property(e => e.CreatedByUserId).HasMaxLength(450).IsRequired();
        entity.Property(e => e.ProcessedByUserId).HasMaxLength(450);
        entity.Property(e => e.AdminNotes).HasMaxLength(500);

        // الكود ثابت لكل مشترك (شركة+جوال) وقد يتكرر عبر طلبات متعددة — ليس فريداً عالمياً.
        entity.HasIndex(e => e.PublicCode);
        entity.HasIndex(e => e.IdempotencyKey).IsUnique();
        entity.HasIndex(e => e.ClientId);
        entity.HasIndex(e => e.NetworkId);
        entity.HasIndex(e => e.Status);
        entity.HasIndex(e => e.CreatedAt);
        entity.HasIndex(e => e.TargetCollectionPointAccountId);
        entity.HasIndex(e => e.ProviderTxnId)
            .IsUnique()
            .HasFilter("[ProviderTxnId] IS NOT NULL");

        entity.HasOne(e => e.Client)
            .WithMany()
            .HasForeignKey(e => e.ClientId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(e => e.Network)
            .WithMany()
            .HasForeignKey(e => e.NetworkId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(e => e.TargetCollectionPointAccount)
            .WithMany()
            .HasForeignKey(e => e.TargetCollectionPointAccountId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        entity.HasOne(e => e.CreatedByUser)
            .WithMany()
            .HasForeignKey(e => e.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(e => e.ProcessedByUser)
            .WithMany()
            .HasForeignKey(e => e.ProcessedByUserId)
            .OnDelete(DeleteBehavior.SetNull)
            .IsRequired(false);
    }
}
