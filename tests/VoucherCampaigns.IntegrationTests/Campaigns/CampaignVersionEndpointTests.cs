using System.Net;
using System.Net.Http.Json;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Application.Campaigns;
using VoucherCampaigns.IntegrationTests.Authentication;

namespace VoucherCampaigns.IntegrationTests.Campaigns;

/// <summary>
/// Versão da campanha exposta ao portal (spec GH-097, ARQ-01): <c>version</c> e <c>ETag</c> nas respostas e <c>If-Match</c>
/// opcional nas escritas, que recusa com 412 a edição feita sobre uma versão antiga.
/// </summary>
public class CampaignVersionEndpointTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory factory;

    public CampaignVersionEndpointTests(ApiFactory factory)
    {
        this.factory = factory;

        // Antes da vigência: o rascunho aceita criação e edição.
        this.factory.Clock.UtcNow = Vouchers.MotorScenario.Setup;
    }

    private HttpClient Analista => factory.CreateClient().WithBearer(TestAuth.CreateToken(factory, Roles.Analista));

    [Fact]
    public async Task NewCampaign_StartsAtVersionOne_AndEachSavedEditAddsOne_WithTheETag()
    {
        var analista = Analista;
        var created = await analista.PostAsJsonAsync(ReadyCampaign.Route, new
        {
            networkId = Infrastructure.Persistence.Seed.DemoDataSeeder.NetworkId,
            name = $"Versão {Guid.NewGuid():N}",
            startsAt = "2026-10-01T08:00:00",
            endsAt = "2026-10-31T23:59:00"
        });
        created.EnsureSuccessStatusCode();
        var campaign = (await created.Content.ReadFromJsonAsync<CampaignResponse>())!;
        Assert.Equal(1, campaign.Version);
        Assert.Equal("\"1\"", created.Headers.ETag?.ToString());

        var edited = await analista.PutAsJsonAsync($"{ReadyCampaign.Route}/{campaign.Id}/quantities", new { totalVoucherLimit = 50 });
        edited.EnsureSuccessStatusCode();
        Assert.Equal(2, (await edited.Content.ReadFromJsonAsync<CampaignResponse>())!.Version);
        Assert.Equal("\"2\"", edited.Headers.ETag?.ToString());

        var read = await analista.GetAsync($"{ReadyCampaign.Route}/{campaign.Id}");
        Assert.Equal(2, (await read.Content.ReadFromJsonAsync<CampaignResponse>())!.Version);
        Assert.Equal("\"2\"", read.Headers.ETag?.ToString());
    }

    [Fact]
    public async Task Write_WithTheCurrentVersion_Saves_AndWithAnOldOne_Returns412WithoutSaving()
    {
        var analista = Analista;
        var id = await ReadyCampaign.CreateAsync(analista);
        var version = await VersionAsync(analista, id);

        // O analista A e o B abrem a mesma versão; o B salva primeiro.
        var saved = await PutQuantitiesAsync(analista, id, 40, $"\"{version}\"");
        saved.EnsureSuccessStatusCode();

        var stale = await PutQuantitiesAsync(analista, id, 70, $"\"{version}\"");

        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        var problem = await TestAuth.ReadProblemAsync(stale);
        Assert.Equal("CAMPAIGN_VERSION_MISMATCH", problem.GetProperty("code").GetString());

        var current = await analista.GetFromJsonAsync<CampaignResponse>($"{ReadyCampaign.Route}/{id}");
        Assert.Equal(40, current!.TotalVoucherLimit);
        Assert.Equal(version + 1, current.Version);
    }

    [Fact]
    public async Task Transition_WithAnOldVersion_Returns412_AndTheCampaignStaysInDraft()
    {
        var analista = Analista;
        var id = await ReadyCampaign.CreateAsync(analista);
        var version = await VersionAsync(analista, id);
        (await PutQuantitiesAsync(analista, id, 30, null)).EnsureSuccessStatusCode();

        using var submit = new HttpRequestMessage(HttpMethod.Post, $"{ReadyCampaign.Route}/{id}/submit");
        submit.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        var response = await analista.SendAsync(submit);

        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.Equal("Draft", (await analista.GetFromJsonAsync<CampaignResponse>($"{ReadyCampaign.Route}/{id}"))!.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("*")]
    public async Task Write_WithoutIfMatch_OrWithAsterisk_SavesAsBefore(string? ifMatch)
    {
        var analista = Analista;
        var id = await ReadyCampaign.CreateAsync(analista);

        var response = await PutQuantitiesAsync(analista, id, 25, ifMatch);

        response.EnsureSuccessStatusCode();
        Assert.Equal(25, (await response.Content.ReadFromJsonAsync<CampaignResponse>())!.TotalVoucherLimit);
    }

    [Theory]
    [InlineData("\"{0}\"")]
    [InlineData("{0}")]
    [InlineData("W/\"{0}\"")]
    public async Task Write_AcceptsTheVersionQuotedUnquotedOrWeak(string format)
    {
        var analista = Analista;
        var id = await ReadyCampaign.CreateAsync(analista);
        var version = await VersionAsync(analista, id);

        var response = await PutQuantitiesAsync(analista, id, 60, string.Format(format, version));

        response.EnsureSuccessStatusCode();
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("\"0\"")]
    [InlineData("\"1\", \"2\"")]
    public async Task Write_WithAMalformedIfMatch_Returns400(string ifMatch)
    {
        var analista = Analista;
        var id = await ReadyCampaign.CreateAsync(analista);

        var response = await PutQuantitiesAsync(analista, id, 60, ifMatch);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await TestAuth.ReadProblemAsync(response);
        Assert.True(problem.GetProperty("errors").TryGetProperty("If-Match", out _));
    }

    private static async Task<int> VersionAsync(HttpClient analista, Guid id) =>
        (await analista.GetFromJsonAsync<CampaignResponse>($"{ReadyCampaign.Route}/{id}"))!.Version;

    private static async Task<HttpResponseMessage> PutQuantitiesAsync(HttpClient client, Guid id, int total, string? ifMatch)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{ReadyCampaign.Route}/{id}/quantities")
        {
            Content = JsonContent.Create(new { totalVoucherLimit = total })
        };

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await client.SendAsync(request);
    }
}
