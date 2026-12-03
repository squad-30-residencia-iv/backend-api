using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using VoucherCampaigns.Infrastructure.Persistence;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using VoucherCampaigns.Api.Authentication;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Infrastructure.Authentication;
using VoucherCampaigns.Infrastructure.Persistence.Seed;

namespace VoucherCampaigns.IntegrationTests.Authentication;

public static class TestAuth
{
    public const string AnalistaEmail = "analista@empresa.com";
    public const string GestorEmail = "gestor@empresa.com";
    public const string AdministradorEmail = "admin@empresa.com";
    public const string Password = "Senha123";

    /// <summary>Aplicação satélite da carga inicial de Development (<c>Auth:Satellite:Apps</c>).</summary>
    public const string SatelliteClientId = "pdv-demo";
    public const string SatelliteSecret = "segredo-local-do-pdv-demo-nao-usar-em-producao";

    public static readonly Guid OtherNetworkId = Guid.Parse("0199e3a0-0000-7000-8000-0000000000ff");

    public static async Task<string> LoginAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, Password));
        response.EnsureSuccessStatusCode();

        return ReadSessionCookie(response);
    }

    public static string ReadSessionCookie(HttpResponseMessage response)
    {
        var header = response.Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith($"{SessionCookie.Name}=", StringComparison.Ordinal));
        var pair = header.Split(';', 2)[0];
        return Uri.UnescapeDataString(pair[(SessionCookie.Name.Length + 1)..]);
    }

    /// <summary>Monta um token como o da Api, permitindo variar papel, rede, validade e chave.</summary>
    public static string CreateToken(
        ApiFactory factory,
        string role = Roles.Analista,
        Guid? networkId = null,
        DateTime? expires = null,
        string? signingKey = null,
        Guid? userId = null)
    {
        var options = factory.Services.GetRequiredService<AuthOptions>();
        var expiresAt = expires ?? DateTime.UtcNow.AddMinutes(10);

        var claims = new Dictionary<string, object>
        {
            [AuthClaimTypes.UserId] = (userId ?? Guid.NewGuid()).ToString(),
            [AuthClaimTypes.Role] = role
        };

        // Como na Api, o administrador da plataforma não tem rede, a não ser que o teste informe uma.
        if (role != Roles.Administrador || networkId is not null)
        {
            claims[AuthClaimTypes.NetworkId] = (networkId ?? DemoDataSeeder.NetworkId).ToString();
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = expiresAt.AddMinutes(-20),
            NotBefore = expiresAt.AddMinutes(-20),
            Expires = expiresAt,
            Claims = claims,
            SigningCredentials = new SigningCredentials(
                JwtAuthService.CreateSigningKey(options with { SigningKey = signingKey ?? options.SigningKey }),
                SecurityAlgorithms.HmacSha256)
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    /// <summary>Monta um token de aplicação satélite como o da Api, permitindo variar escopos, rede, validade e chave.</summary>
    public static string CreateSatelliteToken(
        ApiFactory factory,
        string[]? scopes = null,
        Guid? networkId = null,
        DateTime? expires = null,
        string? signingKey = null,
        bool includeStamp = true)
    {
        var options = factory.Services.GetRequiredService<AuthOptions>();
        var satellite = factory.Services.GetRequiredService<SatelliteAuthOptions>();
        var expiresAt = expires ?? DateTime.UtcNow.AddMinutes(10);

        // O token só vale com o id e o carimbo atuais da aplicação (spec GH-071, D-1).
        using var scope = factory.Services.CreateScope();
        var app = scope.ServiceProvider.GetRequiredService<AppDbContext>().SatelliteApps
            .Single(candidate => candidate.ClientId == SatelliteClientId);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = satellite.Audience,
            IssuedAt = expiresAt.AddMinutes(-20),
            NotBefore = expiresAt.AddMinutes(-20),
            Expires = expiresAt,
            Claims = new Dictionary<string, object>
            {
                [AuthClaimTypes.UserId] = app.Id.ToString(),
                [AuthClaimTypes.ClientId] = SatelliteClientId,
                [AuthClaimTypes.NetworkId] = (networkId ?? DemoDataSeeder.NetworkId).ToString(),
                [AuthClaimTypes.Scope] = scopes ?? [.. SatelliteScopes.All]
            },
            SigningCredentials = new SigningCredentials(
                JwtAuthService.CreateSigningKey(signingKey ?? satellite.SigningKey),
                SecurityAlgorithms.HmacSha256)
        };

        if (includeStamp)
        {
            descriptor.Claims[AuthClaimTypes.Stamp] = app.SecurityStamp;
        }

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public static HttpClient WithBearer(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>
    /// Recurso de outra rede responde igual ao inexistente (spec GH-095, SEC-14): <c>404 NOT_FOUND</c> com a mensagem do
    /// próprio recurso, sem nada que diga que o id existe.
    /// </summary>
    public static async Task AssertHiddenAsync(HttpResponseMessage response, string detail)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await ReadProblemAsync(response);
        Assert.Equal("NOT_FOUND", problem.GetProperty("code").GetString());
        Assert.Equal(detail, problem.GetProperty("detail").GetString());
    }
}
