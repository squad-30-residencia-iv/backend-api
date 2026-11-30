namespace VoucherCampaigns.Application.Authentication;

public interface ITokenRevocation
{
    Task RevokeAsync(string jti, DateTime expiresAtUtc, CancellationToken cancellationToken);

    Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken);
}
