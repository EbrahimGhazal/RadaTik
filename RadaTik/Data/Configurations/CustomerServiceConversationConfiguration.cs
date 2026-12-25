using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class CustomerServiceConversationConfiguration : IEntityTypeConfiguration<CustomerServiceConversation>
{
    public void Configure(EntityTypeBuilder<CustomerServiceConversation> entity)
    {
        entity.HasOne(e => e.Client)
            .WithMany()
            .HasForeignKey(e => e.ClientId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
