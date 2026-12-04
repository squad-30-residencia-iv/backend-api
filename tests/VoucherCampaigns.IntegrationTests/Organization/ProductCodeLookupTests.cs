using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using VoucherCampaigns.Application.Ports;
using VoucherCampaigns.Domain.Catalog;
using VoucherCampaigns.Infrastructure.Persistence;
using static VoucherCampaigns.IntegrationTests.Vouchers.MotorScenario;

namespace VoucherCampaigns.IntegrationTests.Organization;

/// <summary>Busca do produto pelo código na coluna normalizada e indexada (spec GH-071, PERF-04).</summary>
public class ProductCodeLookupTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>Última migração antes de ProductNormalizedCode.</summary>
    private const string PreviousMigration = "20261126232039_CampaignTags";

    [Fact]
    public async Task Lookup_IgnoresCase_AndFollowsTheCodeWhenItChanges()
    {
        var categoryId = await QueryAsync(factory, context => context.Categories.Select(category => category.Id).FirstAsync());
        await using var scope = factory.Services.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogRepository>();
        var code = $"Perf-{Guid.NewGuid():N}"[..20];

        var product = await catalog.CreateProductAsync(new Product { CategoryId = categoryId, Code = code, Name = "Produto PERF-04" }, CancellationToken.None);

        var found = await catalog.GetProductsByCodesAsync([code.ToLowerInvariant()], CancellationToken.None);
        Assert.Equal(product.Id, Assert.Single(found).Id);
        Assert.Equal(code.ToUpperInvariant(), await QueryAsync(factory, context =>
            context.Products.Where(stored => stored.Id == product.Id).Select(stored => stored.NormalizedCode).SingleAsync()));

        var renamed = $"Novo-{Guid.NewGuid():N}"[..20];
        await catalog.UpdateProductAsync(new Product { Id = product.Id, CategoryId = categoryId, Code = renamed, Name = product.Name, IsActive = true }, CancellationToken.None);

        Assert.Single(await catalog.GetProductsByCodesAsync([renamed.ToUpperInvariant()], CancellationToken.None));
        Assert.Empty(await catalog.GetProductsByCodesAsync([code], CancellationToken.None));
    }

    [Fact]
    public async Task Migration_FillsTheNormalizedCodeOfProductsThatAlreadyExist()
    {
        var connectionString = ApiFactory.NewSqliteConnectionString();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connectionString, sqlite => sqlite.MigrationsAssembly("VoucherCampaigns.Infrastructure.Migrations.Sqlite"))
            .Options;

        try
        {
            await using (var context = new AppDbContext(options))
            {
                var migrator = context.GetService<IMigrator>();
                await migrator.MigrateAsync(PreviousMigration);
                await context.Database.ExecuteSqlRawAsync(
                    "INSERT INTO categories (id, name, is_active, created_at) VALUES ('c0000000-0000-0000-0000-000000000001', 'Moda', 1, '2026-11-01 00:00:00');");
                await context.Database.ExecuteSqlRawAsync(
                    "INSERT INTO products (id, category_id, code, name, is_active, created_at) VALUES " +
                    "('p0000000-0000-0000-0000-000000000001', 'c0000000-0000-0000-0000-000000000001', 'mod-Antigo', 'Camiseta', 1, '2026-11-01 00:00:00');");

                await migrator.MigrateAsync();

                var normalized = await context.Database
                    .SqlQueryRaw<string>("SELECT normalized_code AS \"Value\" FROM products WHERE code = 'mod-Antigo'")
                    .SingleAsync();
                Assert.Equal("MOD-ANTIGO", normalized);
            }
        }
        finally
        {
            ApiFactory.DeleteSqliteDatabase(connectionString);
        }
    }
}
