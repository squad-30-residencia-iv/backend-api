using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VoucherCampaigns.Application.Audit;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Application.Campaigns;
using VoucherCampaigns.Application.Vouchers;
using Microsoft.Extensions.DependencyInjection;
using VoucherCampaigns.Domain.Customers;
using VoucherCampaigns.Domain.Organization;
using VoucherCampaigns.Infrastructure.Persistence;
using VoucherCampaigns.Infrastructure.Persistence.Seed;
using VoucherCampaigns.IntegrationTests.Campaigns;
using VoucherCampaigns.IntegrationTests.Vouchers;

namespace VoucherCampaigns.IntegrationTests.Authentication;

/// <summary>
/// Spec GH-095, SEC-14: o recurso de outra rede responde exatamente como o inexistente (status, <c>code</c> e
/// <c>detail</c>), para quem chama não descobrir que o id existe. A rede informada por quem chama continua 403.
/// </summary>
public class NetworkVisibilityEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private HttpClient Outsider(Guid? networkId = null) =>
        factory.CreateClient().WithBearer(TestAuth.CreateToken(factory, Roles.Analista, networkId ?? TestAuth.OtherNetworkId));

    private HttpClient Admin() => MotorScenario.User(factory, Roles.Administrador);

    [Fact]
    public async Task TagAndGroupOfAnotherNetwork_RespondLikeUnknownOnes()
    {
        var tag = await CreateAsync("/api/v1/campaign-tags", new { networkId = DemoDataSeeder.NetworkId, name = $"Tag {Guid.NewGuid():N}"[..20] });
        var group = await CreateAsync("/api/v1/customer-groups", new { networkId = DemoDataSeeder.NetworkId, name = $"Grupo {Guid.NewGuid():N}"[..20] });

        await AssertLikeUnknownAsync($"/api/v1/campaign-tags/{tag}", "/api/v1/campaign-tags/{0}", CampaignTagContract.NotFound);
        await AssertLikeUnknownAsync($"/api/v1/customer-groups/{group}", "/api/v1/customer-groups/{0}", CustomerGroupErrors.NotFoundMessage);

        // O dono da rede continua lendo.
        Assert.Equal(HttpStatusCode.OK, (await MotorScenario.User(factory).GetAsync($"/api/v1/campaign-tags/{tag}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await MotorScenario.User(factory).GetAsync($"/api/v1/customer-groups/{group}")).StatusCode);
    }

    [Fact]
    public async Task GroupOfAnotherNetwork_InThePreviewAndInTheCampaign_IsRefusedLikeAnUnknownGroup()
    {
        factory.Clock.UtcNow = MotorScenario.Setup;
        var foreignGroup = await CreateAsync("/api/v1/customer-groups", new { networkId = DemoDataSeeder.NetworkId, name = $"Grupo {Guid.NewGuid():N}"[..20] });
        var otherNetwork = await AddNetworkAsync();
        var outsider = Outsider(otherNetwork);
        var campaign = await outsider.PostAsJsonAsync("/api/v1/campaigns", new
        {
            networkId = otherNetwork,
            name = "Campanha da outra rede",
            startsAt = "2026-10-01T08:00:00",
            endsAt = "2026-10-31T23:59:00"
        });
        campaign.EnsureSuccessStatusCode();
        var campaignId = (await campaign.Content.ReadFromJsonAsync<CampaignResponse>())!.Id;

        foreach (var groupId in new[] { foreignGroup, Guid.NewGuid() })
        {
            var preview = await outsider.PostAsJsonAsync("/api/v1/customer-groups/preview", new { networkId = otherNetwork, groupIds = new[] { groupId } });
            await AssertProblemAsync(preview, HttpStatusCode.UnprocessableEntity, CustomerGroupErrors.NotFoundCode, CustomerGroupErrors.NotFoundMessage);

            var linked = await outsider.PutAsJsonAsync($"{ReadyCampaign.Route}/{campaignId}/customer-groups", new { groupIds = new[] { groupId } });
            await AssertProblemAsync(linked, HttpStatusCode.UnprocessableEntity, CustomerGroupErrors.NotFoundCode, CustomerGroupErrors.NotFoundMessage);
        }
    }

    [Fact]
    public async Task VoucherAndAuditEntryOfAnotherNetwork_RespondLikeUnknownOnes()
    {
        var scenario = await MotorScenario.ApprovedCampaignAsync(factory);
        var voucher = await MotorScenario.AvailableVoucherAsync(MotorScenario.Satellite(factory), scenario);
        var entries = await MotorScenario.User(factory).GetFromJsonAsync<JsonElement>(
            $"/api/v1/audit-entries?networkId={DemoDataSeeder.NetworkId}&campaignId={scenario.CampaignId}");
        var entry = entries.EnumerateArray().First().GetProperty("id").GetGuid();

        await AssertLikeUnknownAsync($"/api/v1/vouchers/{voucher.Id}", "/api/v1/vouchers/{0}", PortalVoucherContract.VoucherNotFound);
        await AssertLikeUnknownAsync($"/api/v1/audit-entries/{entry}", "/api/v1/audit-entries/{0}", AuditQueryContract.EntryNotFound);

        // A rede dona continua lendo.
        Assert.Equal(HttpStatusCode.OK, (await MotorScenario.User(factory).GetAsync($"/api/v1/vouchers/{voucher.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await MotorScenario.User(factory).GetAsync($"/api/v1/audit-entries/{entry}")).StatusCode);
    }

    [Fact]
    public async Task NetworkInformedByTheCaller_StaysForbidden_ExistingOrNot()
    {
        foreach (var networkId in new[] { DemoDataSeeder.NetworkId, Guid.NewGuid() })
        {
            var response = await Outsider().GetAsync($"{ReadyCampaign.Route}?networkId={networkId}");

            await AssertProblemAsync(response, HttpStatusCode.Forbidden, "SCOPE_FORBIDDEN", "Escopo organizacional fora da sua permissão de acesso");
        }
    }

    private async Task<Guid> AddNetworkAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var network = new Network { Name = $"Rede {Guid.NewGuid():N}", TimeZone = "America/Sao_Paulo" };
        context.Networks.Add(network);
        await context.SaveChangesAsync();

        return network.Id;
    }

    private async Task<Guid> CreateAsync(string route, object body)
    {
        var response = await Admin().PostAsJsonAsync(route, body);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    /// <summary>O recurso de outra rede e um id inexistente dão a mesma resposta.</summary>
    private async Task AssertLikeUnknownAsync(string foreignRoute, string unknownRouteFormat, string detail)
    {
        await TestAuth.AssertHiddenAsync(await Outsider().GetAsync(foreignRoute), detail);
        await TestAuth.AssertHiddenAsync(await Outsider().GetAsync(string.Format(unknownRouteFormat, Guid.NewGuid())), detail);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code, string detail)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await TestAuth.ReadProblemAsync(response);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.Equal(detail, problem.GetProperty("detail").GetString());
    }
}
