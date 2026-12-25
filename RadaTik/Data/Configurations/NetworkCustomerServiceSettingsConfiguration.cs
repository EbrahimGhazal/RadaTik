using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RadaTik.Data.Infrastructure;
using RadaTik.Models;

namespace RadaTik.Data.Configurations;

public sealed class NetworkCustomerServiceSettingsConfiguration : IEntityTypeConfiguration<NetworkCustomerServiceSettings>
{
    public void Configure(EntityTypeBuilder<NetworkCustomerServiceSettings> entity)
    {
        entity.Property(e => e.AiApiKey)
            .HasMaxLength(1024)
            .HasConversion(SensitiveDataConverters.NullableString);
    }
}
