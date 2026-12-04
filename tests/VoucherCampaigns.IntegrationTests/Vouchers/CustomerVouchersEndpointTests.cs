using System.Net;
using System.Net.Http.Json;
using VoucherCampaigns.IntegrationTests.Authentication;
using static VoucherCampaigns.IntegrationTests.Vouchers.MotorScenario;

namespace VoucherCampaigns.IntegrationTests.Vouchers;

/// <summary>US-04.8 e US-07.4: os vouchers do cliente pela API, com o status efetivo.</summary>
public class CustomerVouchersEndpointTests : IClassFixture<ApiFactory>
{
    // Spec GH-097 (SEC-06): a consulta é só por POST, com o CPF no corpo.
    private const string Route = "/api/v1/satellite/customers/vouchers/search";

    private readonly ApiFactory _factory;

    public CustomerVouchersEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Clock.UtcNow = Now;
    }

    [Fact]
    public async Task List_ReturnsTheCustomerVouchersWithTheEffectiveStatusAndFilters()
    {
        var scenario = await ApprovedCampaignAsync(_factory);
        var satellite = Satellite(_factory);
        const string document = "32132132100";

        var provisional = await GrantedAsync(satellite, Purchase(scenario.StoreId, document: document));
        var confirmed = await GrantedAsync(satellite, Purchase(scenario.StoreId, document: document));
        (await satellite.PostAsync($"{ConcessionsRoute}/{confirmed.ConcessionId}/confirm", null)).EnsureSuccessStatusCode();
        var cancelled = await GrantedAsync(satellite, Purchase(scenario.StoreId, document: document));
        (await satellite.PostAsync($"{ConcessionsRoute}/{cancelled.ConcessionId}/cancel", null)).EnsureSuccessStatusCode();

        var all = await SearchAsync(satellite, new { document = "321.321.321-00" });
        var available = await SearchAsync(satellite, new { document, status = "available" });
        var expired = await SearchAsync(satellite, new { document, status = "Expired" });

        Assert.Equal(new[] { confirmed.Voucher!.Id, provisional.Voucher!.Id }.Order(), all!.Select(voucher => voucher.Id).Order());
        Assert.Equal(1, all!.Single(voucher => voucher.Id == confirmed.Voucher.Id).RemainingUses);
        Assert.Equal(confirmed.Voucher.Id, Assert.Single(available!).Id);
        Assert.Empty(expired!);

        _factory.Clock.UtcNow = Now.AddDays(31);
        var later = await SearchAsync(satellite, new { document });
        _factory.Clock.UtcNow = Now;

        Assert.Equal("Expired", later!.Single(voucher => voucher.Id == confirmed.Voucher.Id).Status);
        Assert.DoesNotContain(later!, voucher => voucher.Id == provisional.Voucher.Id);
    }

    [Fact]
    public async Task List_ForACustomerWithoutVouchers_ReturnsEmpty()
    {
        var vouchers = await SearchAsync(Satellite(_factory), new { document = "00000000191" });

        Assert.Empty(vouchers!);
    }

    [Theory]
    [InlineData("1234567890", null)]
    [InlineData("12345678901", "Discarded")]
    [InlineData("12345678901", "Qualquer")]
    public async Task List_WithInvalidDocumentOrStatus_ReturnsValidationProblem(string document, string? status)
    {
        var response = await Satellite(_factory).PostAsJsonAsync(Route, new { document, status });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await TestAuth.ReadProblemAsync(response);
        Assert.Equal("VALIDATION_ERROR", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task List_DoesNotShowVouchersOfAnotherNetwork()
    {
        var scenario = await ApprovedCampaignAsync(_factory);
        var satellite = Satellite(_factory);
        await GrantedAsync(satellite, Purchase(scenario.StoreId, document: "77788899900"));

        var other = await SearchAsync(Satellite(_factory, networkId: TestAuth.OtherNetworkId), new { document = "77788899900" });

        Assert.Empty(other!);
    }

    private static async Task<List<VoucherResponseDto>?> SearchAsync(HttpClient satellite, object body)
    {
        var response = await satellite.PostAsJsonAsync(Route, body);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<List<VoucherResponseDto>>();
    }
}
