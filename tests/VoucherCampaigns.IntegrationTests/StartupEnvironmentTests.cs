using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VoucherCampaigns.Infrastructure.Persistence;

namespace VoucherCampaigns.IntegrationTests;

/// <summary>Subida fora de Development (spec GH-071, superfície HTTP e deploy; ARQ-02 e ARQ-03).</summary>
public class StartupEnvironmentTests
{
    private static readonly Dictionary<string, string?> ProductionSettings = new()
    {
        ["Auth:Jwt:SigningKey"] = "chave-de-teste-com-mais-de-trinta-e-dois-caracteres",
        // Chave própria do satélite fora de Development (spec GH-080, SEC-20).
        ["Auth:Satellite:SigningKey"] = "chave-de-satelite-de-teste-com-mais-de-trinta-e-dois",
        // Fora de Development AllowedHosts não pode ser "*" (spec GH-081).
        ["AllowedHosts"] = "localhost",
    };

    [Fact]
    public async Task Production_StartsWithoutApplyingMigrations()
    {
        var connectionString = ApiFactory.NewSqliteConnectionString();

        try
        {
            using var root = ApiFactory.For("Sqlite", connectionString, settings: ProductionSettings);
            using var production = root.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));

            // Sobe o host. O /health só testa a conexão, então não diz se houve migração; a tabela de histórico diz.
            production.CreateClient();

            using var scope = production.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Empty(await context.Database.GetAppliedMigrationsAsync());
        }
        finally
        {
            ApiFactory.DeleteSqliteDatabase(connectionString);
        }
    }

    [Fact]
    public void Production_WithoutDatabaseSettings_DoesNotStart()
    {
        // Vazio equivale a ausente: o appsettings.json não tem mais a seção Database.
        using var root = ApiFactory.For(provider: string.Empty, connectionString: string.Empty, settings: ProductionSettings);
        using var production = root.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));

        var exception = Assert.Throws<InvalidOperationException>(() => production.CreateClient());

        Assert.Contains("Database__Provider", exception.Message);
    }
}
