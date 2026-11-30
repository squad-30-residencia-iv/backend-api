using Microsoft.EntityFrameworkCore;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Domain.Identity;
using VoucherCampaigns.Infrastructure.Persistence;

namespace VoucherCampaigns.Infrastructure.Authentication;

public class TokenRevocationStore(AppDbContext context) : ITokenRevocation
{
    public async Task RevokeAsync(string jti, DateTime expiresAtUtc, CancellationToken cancellationToken)
    {
        var already = await context.RevokedTokens.AnyAsync(token => token.Jti == jti, cancellationToken);
        if (already)
        {
            return;
        }

        context.RevokedTokens.Add(new RevokedToken(jti, expiresAtUtc));
        await context.SaveChangesAsync(cancellationToken);
    }

    public Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken) =>
        context.RevokedTokens.AnyAsync(token => token.Jti == jti, cancellationToken);
}
