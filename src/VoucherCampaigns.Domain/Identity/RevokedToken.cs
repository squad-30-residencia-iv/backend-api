namespace VoucherCampaigns.Domain.Identity;

/// <summary>JWT de portal revogado no logout, guardado até o vencimento original.</summary>
public class RevokedToken
{
    private RevokedToken()
    {
    }

    public RevokedToken(string jti, DateTime expiresAt)
    {
        Jti = jti;
        ExpiresAt = expiresAt;
    }

    public string Jti { get; private set; } = string.Empty;

    public DateTime ExpiresAt { get; private set; }
}
