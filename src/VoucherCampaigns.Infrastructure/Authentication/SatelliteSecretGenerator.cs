using System.Security.Cryptography;
using VoucherCampaigns.Application.Identity;

namespace VoucherCampaigns.Infrastructure.Authentication;

/// <summary>Segredo <c>sec_</c> + 48 hexadecimais (24 bytes aleatórios); o hash é o PBKDF2 do <see cref="PasswordHasher"/>.</summary>
public class SatelliteSecretGenerator : ISatelliteSecretGenerator
{
    public const string Prefix = "sec_";
    private const int SecretBytes = 24;

    public (string Secret, string Hash) Generate()
    {
        var secret = Prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(SecretBytes)).ToLowerInvariant();

        return (secret, PasswordHasher.Hash(secret));
    }
}
