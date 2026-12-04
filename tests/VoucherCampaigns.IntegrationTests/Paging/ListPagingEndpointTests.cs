using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Infrastructure.Persistence.Seed;
using VoucherCampaigns.IntegrationTests.Authentication;
using VoucherCampaigns.IntegrationTests.Campaigns;
using VoucherCampaigns.IntegrationTests.Vouchers;
using static VoucherCampaigns.IntegrationTests.Vouchers.MotorScenario;

namespace VoucherCampaigns.IntegrationTests.Paging;

/// <summary>
/// Paginação opcional nas listagens que faltavam (spec GH-097, PERF-03): <c>page</c> e <c>pageSize</c> paginam em ordem
/// estável, o total vai no <c>X-Total-Count</c> e, sem os dois, a rota traz tudo, como antes.
/// </summary>
public class ListPagingEndpointTests : IClassFixture<ApiFactory>
{
    private const string TotalHeader = "X-Total-Count";
    private readonly ApiFactory _factory;

    public ListPagingEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Clock.UtcNow = Now;
    }

    private HttpClient Admin => User(_factory, Roles.Administrador);

    private HttpClient Analista => User(_factory);

    [Fact]
    public async Task Networks_Paginate()
    {
        await CreateAsync(Admin, "/api/v1/networks", new { name = $"Rede {Guid.NewGuid():N}", timeZone = "America/Sao_Paulo" });
        await AssertPagesAsync(Admin, "/api/v1/networks");
    }

    [Fact]
    public async Task Regions_Paginate()
    {
        await CreateAsync(Admin, "/api/v1/regions", new { networkId = DemoDataSeeder.NetworkId, name = $"Região {Guid.NewGuid():N}" });
        await AssertPagesAsync(Analista, $"/api/v1/regions?networkId={DemoDataSeeder.NetworkId}");
    }

    [Fact]
    public Task Establishments_Paginate() => AssertPagesAsync(Analista, $"/api/v1/establishments?regionId={DemoDataSeeder.RegionId}");

    [Fact]
    public Task Categories_Paginate() => AssertPagesAsync(Analista, "/api/v1/categories");

    [Fact]
    public Task Products_Paginate() => AssertPagesAsync(Analista, "/api/v1/products");

    [Fact]
    public async Task CampaignTags_Paginate()
    {
        await CreateAsync(Admin, "/api/v1/campaign-tags", new { networkId = DemoDataSeeder.NetworkId, name = $"Tag {Guid.NewGuid():N}"[..20] });
        await CreateAsync(Admin, "/api/v1/campaign-tags", new { networkId = DemoDataSeeder.NetworkId, name = $"Tag {Guid.NewGuid():N}"[..20] });
        await AssertPagesAsync(Analista, $"/api/v1/campaign-tags?networkId={DemoDataSeeder.NetworkId}");
    }

    [Fact]
    public async Task CustomerGroups_Paginate()
    {
        await CreateAsync(Admin, "/api/v1/customer-groups", new { networkId = DemoDataSeeder.NetworkId, name = $"Grupo {Guid.NewGuid():N}" });
        await CreateAsync(Admin, "/api/v1/customer-groups", new { networkId = DemoDataSeeder.NetworkId, name = $"Grupo {Guid.NewGuid():N}" });
        await AssertPagesAsync(Analista, $"/api/v1/customer-groups?networkId={DemoDataSeeder.NetworkId}");
    }

    [Fact]
    public async Task SatelliteApps_Paginate()
    {
        foreach (var _ in Enumerable.Range(0, 2))
        {
            await CreateAsync(Admin, "/api/v1/satellite/apps", new
            {
                name = $"App {Guid.NewGuid():N}",
                clientId = $"app-{Guid.NewGuid():N}",
                networkId = DemoDataSeeder.NetworkId,
                scopes = new[] { SatelliteScopes.ReadCampaigns }
            });
        }

        await AssertPagesAsync(Admin, $"/api/v1/satellite/apps?networkId={DemoDataSeeder.NetworkId}");
    }

    [Fact]
    public async Task AuditEntries_Paginate()
    {
        _factory.Clock.UtcNow = Setup;
        await ReadyCampaign.CreateAsync(Analista);
        _factory.Clock.UtcNow = Now;
        await AssertPagesAsync(Analista, $"/api/v1/audit-entries?networkId={DemoDataSeeder.NetworkId}");
    }

    [Fact]
    public async Task SatelliteCustomerVouchersSearch_Paginates_WithTheStatusFilteredInTheDatabase()
    {
        var scenario = await ApprovedCampaignAsync(_factory);
        var satellite = Satellite(_factory);
        var document = TestCpf.New();
        await AvailableVoucherAsync(satellite, scenario, document);
        await AvailableVoucherAsync(satellite, scenario, document);
        var discarded = await GrantedAsync(satellite, Purchase(scenario.StoreId, document: document));
        (await satellite.PostAsync($"{ConcessionsRoute}/{discarded.ConcessionId}/cancel", null)).EnsureSuccessStatusCode();
        const string route = "/api/v1/satellite/customers/vouchers/search";

        var all = await satellite.PostAsJsonAsync(route, new { document });
        var first = await satellite.PostAsJsonAsync(route, new { document, page = 1, pageSize = 1 });
        var second = await satellite.PostAsJsonAsync(route, new { document, page = 2, pageSize = 1 });
        var available = await satellite.PostAsJsonAsync(route, new { document, status = "Available", page = 1, pageSize = 1 });
        var invalid = await satellite.PostAsJsonAsync(route, new { document, pageSize = 101 });

        // O descartado fica fora sem filtro, e o total conta só o que a lista mostra.
        var ids = await IdsAsync(all);
        Assert.Equal(2, ids.Count);
        Assert.Equal("2", Total(all));
        Assert.Equal([ids[0]], await IdsAsync(first));
        Assert.Equal([ids[1]], await IdsAsync(second));
        Assert.Equal("2", Total(first));
        Assert.Equal("2", Total(available));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    /// <summary>Sem página traz tudo; páginas de 1 item seguem a mesma ordem; o total vem nas duas; página inválida é 400.</summary>
    private static async Task AssertPagesAsync(HttpClient client, string route)
    {
        var separator = route.Contains('?') ? '&' : '?';

        var all = await client.GetAsync(route);
        all.EnsureSuccessStatusCode();
        var ids = await IdsAsync(all);
        Assert.True(ids.Count >= 2, $"{route} precisa de ao menos 2 itens para o teste.");
        Assert.Equal(ids.Count.ToString(), Total(all));

        var first = await client.GetAsync($"{route}{separator}page=1&pageSize=1");
        var second = await client.GetAsync($"{route}{separator}page=2&pageSize=1");
        var last = await client.GetAsync($"{route}{separator}page={ids.Count + 1}&pageSize=1");

        Assert.Equal([ids[0]], await IdsAsync(first));
        Assert.Equal([ids[1]], await IdsAsync(second));
        Assert.Empty(await IdsAsync(last));
        Assert.Equal(ids.Count.ToString(), Total(first));
        Assert.Equal(ids.Count.ToString(), Total(last));

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{route}{separator}page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{route}{separator}pageSize=101")).StatusCode);
    }

    private static async Task CreateAsync(HttpClient client, string route, object body) =>
        (await client.PostAsJsonAsync(route, body)).EnsureSuccessStatusCode();

    private static string? Total(HttpResponseMessage response) =>
        response.Headers.TryGetValues(TotalHeader, out var values) ? values.Single() : null;

    private static async Task<List<string>> IdsAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        var items = await response.Content.ReadFromJsonAsync<JsonElement>();

        return items.EnumerateArray().Select(item => item.GetProperty("id").ToString()).ToList();
    }
}
