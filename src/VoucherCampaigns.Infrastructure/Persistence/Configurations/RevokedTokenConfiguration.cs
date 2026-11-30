using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VoucherCampaigns.Domain.Identity;

namespace VoucherCampaigns.Infrastructure.Persistence.Configurations;

public class RevokedTokenConfiguration : IEntityTypeConfiguration<RevokedToken>
{
    public void Configure(EntityTypeBuilder<RevokedToken> builder)
    {
        builder.ToTable("revoked_tokens");
        builder.HasKey(token => token.Jti);
        builder.Property(token => token.Jti).HasMaxLength(36).ValueGeneratedNever();
        builder.Property(token => token.ExpiresAt).IsRequired();
    }
}
