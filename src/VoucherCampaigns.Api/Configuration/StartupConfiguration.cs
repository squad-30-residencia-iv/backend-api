using VoucherCampaigns.Api.Authentication;
using VoucherCampaigns.Api.Cors;
using VoucherCampaigns.Application.Vouchers;
using VoucherCampaigns.Infrastructure.Authentication;
using VoucherCampaigns.Infrastructure.Persistence;

namespace VoucherCampaigns.Api.Configuration;

/// <summary>
/// Confere toda a configuração na subida (spec GH-095, QUA-06), antes do <c>--migrate</c> e da primeira requisição:
/// cada <c>FromConfiguration</c> valida a sua seção ao ser resolvido. É feito à mão, e não com <c>ValidateOnStart</c>,
/// porque este só roda no <c>StartAsync</c> do host, e o <c>--migrate</c> termina antes dele (D-1).
/// </summary>
public static class StartupConfiguration
{
    public static void ValidateConfiguration(this IServiceProvider services, IHostEnvironment environment)
    {
        var auth = services.GetRequiredService<AuthOptions>();
        var satellite = services.GetRequiredService<SatelliteAuthOptions>();
        services.GetRequiredService<LoginRateLimitOptions>();
        services.GetRequiredService<SatelliteTokenRateLimitOptions>();
        services.GetRequiredService<VoucherOptions>();
        // Sem banco configurado a API não sobe (spec GH-071, D-2; ARQ-03): antes a migração do boot validava isso por acaso.
        services.GetRequiredService<DatabaseOptions>();
        services.GetRequiredService<PortalCorsOptions>();

        if (environment.IsDevelopment())
        {
            return;
        }

        // As chaves de desenvolvimento estão no repositório (spec GH-066, D-7; SEC-07): fora de Development, a API não sobe com elas.
        if (auth.SigningKey.Contains(AuthOptions.DevelopmentKeyMarker, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "A chave JWT de desenvolvimento não pode ser usada fora de Development. Defina Auth__Jwt__SigningKey.");
        }

        if (satellite.SigningKey.Contains(AuthOptions.DevelopmentKeyMarker, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "A chave do satélite de desenvolvimento não pode ser usada fora de Development. Defina Auth__Satellite__SigningKey.");
        }
    }
}
