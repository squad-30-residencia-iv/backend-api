using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using VoucherCampaigns.Infrastructure.Authentication;

namespace VoucherCampaigns.Api.Security;

/// <summary>
/// Endurecimento de produção (spec GH-081, fatia 1): SEC-12 (Forwarded Headers e HSTS), SEC-13
/// (<c>AllowedHosts</c>), F-05 (cabeçalhos de segurança da API) e SEC-07 (valor de desenvolvimento
/// na configuração de <c>Auth</c> fora de Development).
/// A configuração é lida de forma preguiçosa, depois do <c>Build()</c>, como as demais opções da API,
/// para valer também com a configuração que o <c>ApiFactory</c> injeta nos testes.
/// </summary>
public static class ProductionHardeningExtensions
{
    /// <summary>Registra as opções. A validação roda em <see cref="UseProductionHardening"/>.</summary>
    public static WebApplicationBuilder AddProductionHardening(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddSingleton(provider => LoadForwarded(provider.GetRequiredService<IConfiguration>()));
        builder.Services.AddSingleton(provider => LoadSecurity(provider.GetRequiredService<IConfiguration>()));

        builder.Services.AddOptions<ForwardedHeadersOptions>()
            .Configure<ForwardedHeadersSettings>((options, settings) =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.ForwardLimit = settings.ForwardLimit;

                options.KnownProxies.Clear();
                options.KnownIPNetworks.Clear();
                foreach (var proxy in ParseProxies(settings))
                {
                    options.KnownProxies.Add(proxy);
                }

                foreach (var network in ParseNetworks(settings))
                {
                    options.KnownIPNetworks.Add(network);
                }
            });

        builder.Services.AddOptions<HstsOptions>()
            .Configure<SecurityHeadersSettings>((options, settings) =>
            {
                options.MaxAge = TimeSpan.FromDays(settings.HstsMaxAgeDays);
                options.IncludeSubDomains = settings.HstsIncludeSubDomains;
                options.Preload = settings.HstsPreload;
            });

        builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
        return builder;
    }

    /// <summary>
    /// Valida a configuração (falha na inicialização, não na primeira requisição) e registra, na ordem:
    /// Forwarded Headers, cabeçalhos de segurança e HSTS. O filtro de hosts (<c>AllowedHosts</c>) é inserido
    /// pelo próprio host da aplicação, antes de qualquer middleware. Deve ser chamado antes do
    /// <c>UseHttpsRedirection</c>, do <c>UseCors</c> e do <c>UseRateLimiter</c>.
    /// </summary>
    public static WebApplication UseProductionHardening(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var forwarded = app.Services.GetRequiredService<ForwardedHeadersSettings>();
        var security = app.Services.GetRequiredService<SecurityHeadersSettings>();
        var isDevelopment = app.Environment.IsDevelopment();
        var relaxed = IsRelaxed(app.Environment);

        ValidateAllowedHosts(app.Configuration, app.Environment);
        ValidateNoDevelopmentSecrets(app.Configuration, app.Environment);

        if (forwarded.IsEnabled)
        {
            _ = app.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
            app.UseForwardedHeaders();
        }

        if (security.Enabled)
        {
            app.Use(async (context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    ApplySecurityHeaders(context, security, isDevelopment);
                    return Task.CompletedTask;
                });
                await next();
            });
        }

        if (!relaxed)
        {
            app.UseHsts();
        }

        return app;
    }

    private static void ApplySecurityHeaders(HttpContext context, SecurityHeadersSettings settings, bool isDevelopment)
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";

        if (!isDevelopment && !string.IsNullOrWhiteSpace(settings.ContentSecurityPolicy))
        {
            headers["Content-Security-Policy"] = settings.ContentSecurityPolicy;
        }

        if (!headers.ContainsKey("Cache-Control") && context.Request.Path.StartsWithSegments("/api"))
        {
            headers["Cache-Control"] = "no-store";
        }
    }

    /// <summary>Development e Testing não exigem as travas de produção.</summary>
    private static bool IsRelaxed(IHostEnvironment environment) =>
        environment.IsDevelopment() || environment.IsEnvironment("Testing");

    private static ForwardedHeadersSettings LoadForwarded(IConfiguration configuration)
    {
        var settings = configuration.GetSection(ForwardedHeadersSettings.SectionName)
            .Get<ForwardedHeadersSettings>() ?? new ForwardedHeadersSettings();

        _ = ParseProxies(settings);
        _ = ParseNetworks(settings);

        return settings;
    }

    private static SecurityHeadersSettings LoadSecurity(IConfiguration configuration)
    {
        var settings = configuration.GetSection(SecurityHeadersSettings.SectionName)
            .Get<SecurityHeadersSettings>() ?? new SecurityHeadersSettings();

        if (settings.HstsMaxAgeDays is < 1 or > 730)
        {
            throw Invalid($"{SecurityHeadersSettings.SectionName}:HstsMaxAgeDays deve ficar entre 1 e 730.");
        }

        if (settings.ContentSecurityPolicy.Contains('\r') || settings.ContentSecurityPolicy.Contains('\n'))
        {
            throw Invalid($"{SecurityHeadersSettings.SectionName}:ContentSecurityPolicy não pode ter quebra de linha.");
        }

        return settings;
    }

    private static void ValidateAllowedHosts(IConfiguration configuration, IHostEnvironment environment)
    {
        if (IsRelaxed(environment))
        {
            return;
        }

        var hosts = (configuration["AllowedHosts"] ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (hosts.Length == 0 || hosts.Any(host => host == "*"))
        {
            throw Invalid(
                "AllowedHosts deve listar os hosts da API (separados por ';') fora de Development; '*' não é aceito.");
        }
    }

    /// <summary>SEC-07: valor marcado como de desenvolvimento na seção Auth não sobe fora de Development.</summary>
    private static void ValidateNoDevelopmentSecrets(IConfiguration configuration, IHostEnvironment environment)
    {
        if (IsRelaxed(environment))
        {
            return;
        }

        foreach (var (key, value) in configuration.GetSection("Auth").AsEnumerable())
        {
            if (value is not null
                && value.Contains(AuthOptions.DevelopmentKeyMarker, StringComparison.OrdinalIgnoreCase))
            {
                throw Invalid($"{key} tem um valor de desenvolvimento e não pode ser usado fora de Development.");
            }
        }
    }

    private static IPAddress[] ParseProxies(ForwardedHeadersSettings settings)
    {
        if (settings.ForwardLimit is < 1 or > 10)
        {
            throw Invalid($"{ForwardedHeadersSettings.SectionName}:ForwardLimit deve ficar entre 1 e 10.");
        }

        var result = new List<IPAddress>();
        foreach (var raw in settings.KnownProxies)
        {
            if (!IPAddress.TryParse(raw.Trim(), out var address))
            {
                throw Invalid($"{ForwardedHeadersSettings.SectionName}:KnownProxies tem um IP inválido: '{raw}'.");
            }

            result.Add(address);
        }

        return [.. result];
    }

    private static System.Net.IPNetwork[] ParseNetworks(ForwardedHeadersSettings settings)
    {
        var result = new List<System.Net.IPNetwork>();
        foreach (var raw in settings.KnownNetworks)
        {
            if (!System.Net.IPNetwork.TryParse(raw.Trim(), out var network))
            {
                throw Invalid($"{ForwardedHeadersSettings.SectionName}:KnownNetworks tem um CIDR inválido: '{raw}'.");
            }

            result.Add(network);
        }

        return [.. result];
    }

    private static InvalidOperationException Invalid(string message) =>
        new($"Configuração inválida: {message}");
}
