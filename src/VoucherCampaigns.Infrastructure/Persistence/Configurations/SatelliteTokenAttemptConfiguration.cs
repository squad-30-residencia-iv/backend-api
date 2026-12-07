using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VoucherCampaigns.Domain.Identity;

namespace VoucherCampaigns.Infrastructure.Persistence.Configurations;

public class SatelliteTokenAttemptConfiguration : IEntityTypeConfiguration<SatelliteTokenAttempt>
{
    public void Configure(EntityTypeBuilder<SatelliteTokenAttempt> builder)
    {
        builder.ToTable("satellite_token_attempts");
        builder.HasKey(attempt => attempt.Key);
        builder.Property(attempt => attempt.Key).HasMaxLength(160).ValueGeneratedNever().IsRequired();
        builder.Property(attempt => attempt.FailedCount).IsRequired();
        builder.Property(attempt => attempt.FirstAttemptAt).IsRequired();
        builder.Property(attempt => attempt.UpdatedAt).IsRequired();
        builder.HasIndex(attempt => attempt.UpdatedAt);
    }
}
