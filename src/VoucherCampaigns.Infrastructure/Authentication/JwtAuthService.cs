using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using VoucherCampaigns.Application.Authentication;

namespace VoucherCampaigns.Infrastructure.Authentication;

public class JwtAuthService(
    AuthOptions options,
    IUserCredentialStore credentialStore,
    TimeProvider timeProvider,
    ILogger<JwtAuthService> logger) : IAuthService
{
    public const string SuccessMessage = "Autenticação realizada com sucesso.";

    public async Task<AuthenticatedSession?> AuthenticateAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var account = await credentialStore.FindByCredentialsAsync(request.Email, request.Password, cancellationToken);

        if (account is null)
        {
            logger.LogInformation(AuthLogEvents.LoginFailed, "Login recusado para {Email}", email);
            return null;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var lifetime = TimeSpan.FromMinutes(options.ExpirationMinutes);

        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("D"),
            [AuthClaimTypes.UserId] = account.UserId.ToString(),
            [AuthClaimTypes.Role] = account.Role
        };

        // O administrador da plataforma não tem rede: o token sai sem escopoId.
        if (account.NetworkId is { } networkId)
        {
            claims[AuthClaimTypes.NetworkId] = networkId.ToString();
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.Add(lifetime),
            Claims = claims,
            SigningCredentials = new SigningCredentials(CreateSigningKey(options), SecurityAlgorithms.HmacSha256)
        };

        var token = new JsonWebTokenHandler().CreateToken(descriptor);
        var profile = new UserProfileResponse(account.UserId, account.Email, account.Name, account.Role, account.NetworkId);

        var response = new SessionResponse((int)lifetime.TotalSeconds, SuccessMessage, profile);
        logger.LogInformation(AuthLogEvents.LoginSucceeded, "Login aceito para {Email} {UserId}", email, account.UserId);
        return new AuthenticatedSession(token, response);
    }

    public static SymmetricSecurityKey CreateSigningKey(AuthOptions options) => CreateSigningKey(options.SigningKey);

    public static SymmetricSecurityKey CreateSigningKey(string signingKey) =>
        new(Encoding.UTF8.GetBytes(signingKey));
}
