using System.Net.Http.Json;
using System.Text.Json;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Infrastructure.Persistence.Seed;
using VoucherCampaigns.IntegrationTests.Authentication;
using VoucherCampaigns.IntegrationTests.Campaigns;
using static VoucherCampaigns.IntegrationTests.Vouchers.MotorScenario;

namespace VoucherCampaigns.IntegrationTests.Vouchers;

/// <summary>A campanha em lote continua na lista de vigentes do PDV, marcada (spec GH-079, lote na lista de vigentes).</summary>
public class BatchCampaignSatelliteListTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task SatelliteCampaignList_ShowsTheBatchCampaign_FlaggedAndWithoutAttributes()
    {
        var batchId = await ApprovedBatchCampaignAsync();
        var automatic = await ApprovedCampaignAsync(factory);
        factory.Clock.UtcNow = Now;

        var listed = await Satellite(factory).GetFromJsonAsync<JsonElement>(SatelliteCampaignsRoute);
        var batch = listed.EnumerateArray().Single(entry => entry.GetProperty("id").GetGuid() == batchId);
        var regular = listed.EnumerateArray().Single(entry => entry.GetProperty("id").GetGuid() == automatic.CampaignId);

        Assert.True(batch.GetProperty("batch").GetBoolean());
        Assert.Empty(batch.GetProperty("requiredAttributes").EnumerateArray());
        Assert.Empty(batch.GetProperty("historyWindows").EnumerateArray());
        Assert.False(regular.GetProperty("batch").GetBoolean());
    }

    private async Task<Guid> ApprovedBatchCampaignAsync()
    {
        var admin = factory.CreateClient().WithBearer(TestAuth.CreateToken(factory, Roles.Administrador));
        var created = await admin.PostAsJsonAsync("/api/v1/customer-groups", new
        {
            networkId = DemoDataSeeder.NetworkId,
            name = $"Lote {Guid.NewGuid():N}"
        });
        created.EnsureSuccessStatusCode();
        var groupId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync($"/api/v1/customer-groups/{groupId}/members", new { documents = new[] { "11144477735" } }))
            .EnsureSuccessStatusCode();

        factory.Clock.UtcNow = Setup;
        var analista = User(factory);
        var storeId = await NewStoreAsync(factory);
        var campaignId = await ReadyCampaign.CreateAsync(analista);
        (await analista.PutAsJsonAsync($"{ReadyCampaign.Route}/{campaignId}/scopes", new
        {
            scopes = new[] { new { establishmentId = storeId, channels = new[] { "Physical" } } }
        })).EnsureSuccessStatusCode();
        (await analista.PutAsJsonAsync($"{ReadyCampaign.Route}/{campaignId}/quantities",
            new { totalVoucherLimit = 10, perCustomerVoucherLimit = 1 })).EnsureSuccessStatusCode();
        (await analista.PutAsJsonAsync($"{ReadyCampaign.Route}/{campaignId}/customer-groups", new { groupIds = new[] { groupId } }))
            .EnsureSuccessStatusCode();
        (await analista.PostAsync($"{ReadyCampaign.Route}/{campaignId}/submit", null)).EnsureSuccessStatusCode();
        (await User(factory, Roles.Gestor).PostAsync($"{ReadyCampaign.Route}/{campaignId}/approve", null)).EnsureSuccessStatusCode();

        return campaignId;
    }
}
