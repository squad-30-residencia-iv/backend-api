using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Application.Campaigns;
using VoucherCampaigns.Application.Vouchers;
using VoucherCampaigns.Domain.Audit;
using VoucherCampaigns.Domain.Vouchers;
using VoucherCampaigns.Infrastructure.Persistence.Seed;
using VoucherCampaigns.IntegrationTests.Authentication;
using VoucherCampaigns.IntegrationTests.Campaigns;

namespace VoucherCampaigns.IntegrationTests.Vouchers;

/// <summary>Emissão do lote na virada da vigência (spec GH-079).</summary>
public class BatchIssuanceTests : IClassFixture<ApiFactory>
{
    private const string FirstDocument = "11144477735";
    private const string SharedDocument = "52998224725";
    private const string ThirdDocument = "39053344705";

    private readonly ApiFactory _factory;

    public BatchIssuanceTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task ClockReachesStart_IssuesTheUnion_AndSecondPassDoesNotDuplicate()
    {
        var (campaignId, storeId) = await SubmitBatchAsync(4, 2, [FirstDocument, SharedDocument], [SharedDocument]);

        var approved = await Gestor().PostAsync($"{ReadyCampaign.Route}/{campaignId}/approve", null);
        approved.EnsureSuccessStatusCode();
        var scheduled = await approved.Content.ReadFromJsonAsync<CampaignResponse>();
        Assert.Equal("Scheduled", scheduled!.Status);
        Assert.Equal(0, scheduled.IssuedVouchers);
        Assert.DoesNotContain(campaignId, await DueAsync());

        _factory.Clock.UtcNow = MotorScenario.Now;
        Assert.Contains(campaignId, await DueAsync());
        Assert.Equal(4, await IssueAsync(campaignId));

        var vouchers = await VouchersAsync(campaignId);
        Assert.Equal(4, vouchers.Count);
        Assert.All(vouchers, voucher => Assert.Equal(VoucherStatus.Available, voucher.Status));
        Assert.All(vouchers, voucher => Assert.StartsWith(BatchIssuer.TransactionPrefix, voucher.Concession!.TransactionId, StringComparison.Ordinal));
        Assert.Equal(2, vouchers.Count(voucher => voucher.CustomerDocument == FirstDocument));
        Assert.Equal(2, vouchers.Count(voucher => voucher.CustomerDocument == SharedDocument));
        Assert.Equal(4, await AuditCountAsync(campaignId));

        var stored = await MotorScenario.StoredCampaignAsync(_factory, campaignId);
        Assert.Equal(4, stored.IssuedVouchers);
        Assert.Equal(0, stored.ReservedVouchers);
        Assert.DoesNotContain(campaignId, await DueAsync());
        Assert.Equal(0, await IssueAsync(campaignId));
        Assert.Equal(4, (await VouchersAsync(campaignId)).Count);

        await MotorScenario.NotGrantedAsync(
            MotorScenario.Satellite(_factory),
            MotorScenario.Purchase(storeId, document: FirstDocument),
            "NoCampaignMatched");
    }

    [Fact]
    public async Task ApproveWhenAlreadyActive_IssuesImmediately()
    {
        var (campaignId, _) = await SubmitBatchAsync(2, 1, [FirstDocument], [SharedDocument]);
        _factory.Clock.UtcNow = MotorScenario.Now;

        var approved = await Gestor().PostAsync($"{ReadyCampaign.Route}/{campaignId}/approve", null);
        approved.EnsureSuccessStatusCode();
        var body = await approved.Content.ReadFromJsonAsync<CampaignResponse>();
        Assert.Equal(2, body!.IssuedVouchers);
        Assert.Equal(0, body.ReservedVouchers);
        Assert.Equal("SoldOut", body.Status);
        Assert.Equal(2, (await VouchersAsync(campaignId)).Count(voucher => voucher.Status == VoucherStatus.Available));
        Assert.Equal(0, await IssueAsync(campaignId));
    }

    [Fact]
    public async Task Ceiling_StopsWhenTheBalanceRunsOut()
    {
        var groupId = await CreateGroupAsync(FirstDocument, ThirdDocument);
        var (campaignId, _) = await SubmitLinkedAsync(2, 1, groupId);
        (await Gestor().PostAsync($"{ReadyCampaign.Route}/{campaignId}/approve", null)).EnsureSuccessStatusCode();

        // CPF novo depois da aprovação: a união cresce, o teto gravado não.
        (await Admin().PutAsJsonAsync($"/api/v1/customer-groups/{groupId}/members", new
        {
            documents = new[] { FirstDocument, ThirdDocument, SharedDocument }
        })).EnsureSuccessStatusCode();

        _factory.Clock.UtcNow = MotorScenario.Now;
        Assert.Equal(2, await IssueAsync(campaignId));

        var documents = (await VouchersAsync(campaignId))
            .Select(voucher => voucher.CustomerDocument)
            .OrderBy(document => document)
            .ToList();
        Assert.Equal([FirstDocument, ThirdDocument], documents);
        Assert.Equal(0, await IssueAsync(campaignId));
    }

    [Fact]
    public async Task PausedAndEnded_DoNotIssue()
    {
        var (pausedId, _) = await SubmitBatchAsync(1, 1, [FirstDocument]);
        (await Gestor().PostAsync($"{ReadyCampaign.Route}/{pausedId}/approve", null)).EnsureSuccessStatusCode();
        _factory.Clock.UtcNow = MotorScenario.Now;
        (await MotorScenario.User(_factory).PostAsync($"{ReadyCampaign.Route}/{pausedId}/pause", null)).EnsureSuccessStatusCode();
        Assert.DoesNotContain(pausedId, await DueAsync());
        Assert.Equal(0, await IssueAsync(pausedId));
        Assert.Empty(await VouchersAsync(pausedId));

        var (endedId, _) = await SubmitBatchAsync(1, 1, [SharedDocument]);
        (await Gestor().PostAsync($"{ReadyCampaign.Route}/{endedId}/approve", null)).EnsureSuccessStatusCode();
        _factory.Clock.UtcNow = ReadyCampaign.EndsAt.AddMinutes(2);
        Assert.DoesNotContain(endedId, await DueAsync());
        Assert.Equal(0, await IssueAsync(endedId));
        Assert.Empty(await VouchersAsync(endedId));
    }

    [Fact]
    public async Task Cancel_InvalidatesAvailableVouchers_AndDoesNotIssueMore()
    {
        var (campaignId, _) = await SubmitBatchAsync(1, 1, [FirstDocument]);
        _factory.Clock.UtcNow = MotorScenario.Now;
        (await Gestor().PostAsync($"{ReadyCampaign.Route}/{campaignId}/approve", null)).EnsureSuccessStatusCode();
        Assert.Equal(VoucherStatus.Available, Assert.Single(await VouchersAsync(campaignId)).Status);

        var cancelled = await MotorScenario.User(_factory).PostAsJsonAsync(
            $"{ReadyCampaign.Route}/{campaignId}/cancel", new { reason = "Lote encerrado" });
        cancelled.EnsureSuccessStatusCode();

        Assert.Equal(VoucherStatus.Cancelled, Assert.Single(await VouchersAsync(campaignId)).Status);
        Assert.DoesNotContain(campaignId, await DueAsync());
        Assert.Equal(0, await IssueAsync(campaignId));
        Assert.Single(await VouchersAsync(campaignId));
    }

    [Fact]
    public async Task CampaignWithoutGroups_StaysOnTheMotor()
    {
        var scenario = await MotorScenario.ApprovedCampaignAsync(_factory);
        Assert.DoesNotContain(scenario.CampaignId, await DueAsync());
        await MotorScenario.GrantedAsync(MotorScenario.Satellite(_factory), MotorScenario.Purchase(scenario.StoreId));
    }

    private Task<(Guid CampaignId, Guid StoreId)> SubmitBatchAsync(
        int total, int perCustomer, params string[][] groups) =>
        SubmitGroupsAsync(total, perCustomer, groups);

    private async Task<(Guid CampaignId, Guid StoreId)> SubmitGroupsAsync(
        int total, int perCustomer, IReadOnlyList<string[]> groups)
    {
        var groupIds = new List<Guid>();

        foreach (var documents in groups)
        {
            groupIds.Add(await CreateGroupAsync(documents));
        }

        return await SubmitLinkedAsync(total, perCustomer, [.. groupIds]);
    }

    private async Task<(Guid CampaignId, Guid StoreId)> SubmitLinkedAsync(
        int total, int perCustomer, params Guid[] groupIds)
    {
        _factory.Clock.UtcNow = MotorScenario.Setup;
        var analista = MotorScenario.User(_factory);
        var storeId = await MotorScenario.NewStoreAsync(_factory);
        var campaignId = await ReadyCampaign.CreateAsync(analista);
        (await analista.PutAsJsonAsync($"{ReadyCampaign.Route}/{campaignId}/scopes", new
        {
            scopes = new[] { new { establishmentId = storeId, channels = new[] { "Physical" } } }
        })).EnsureSuccessStatusCode();
        (await analista.PutAsJsonAsync(
            $"{ReadyCampaign.Route}/{campaignId}/quantities",
            new { totalVoucherLimit = total, perCustomerVoucherLimit = perCustomer })).EnsureSuccessStatusCode();
        (await analista.PutAsJsonAsync(
            $"{ReadyCampaign.Route}/{campaignId}/customer-groups",
            new { groupIds })).EnsureSuccessStatusCode();
        (await analista.PostAsync($"{ReadyCampaign.Route}/{campaignId}/submit", null)).EnsureSuccessStatusCode();

        return (campaignId, storeId);
    }

    private async Task<Guid> CreateGroupAsync(params string[] documents)
    {
        var response = await Admin().PostAsJsonAsync("/api/v1/customer-groups", new
        {
            networkId = DemoDataSeeder.NetworkId,
            name = $"Lote {Guid.NewGuid():N}"
        });
        response.EnsureSuccessStatusCode();
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await Admin().PutAsJsonAsync(
            $"/api/v1/customer-groups/{id}/members",
            new { documents = documents.Distinct().ToArray() })).EnsureSuccessStatusCode();

        return id;
    }

    private async Task<int> IssueAsync(Guid campaignId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var issuer = scope.ServiceProvider.GetRequiredService<IBatchIssuer>();

        return await issuer.IssueCampaignAsync(campaignId, _factory.Clock.GetUtcNow().UtcDateTime, CancellationToken.None);
    }

    private async Task<IReadOnlyList<Guid>> DueAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var issuer = scope.ServiceProvider.GetRequiredService<IBatchIssuer>();

        return await issuer.DueCampaignIdsAsync(_factory.Clock.GetUtcNow().UtcDateTime, CancellationToken.None);
    }

    private Task<List<Voucher>> VouchersAsync(Guid campaignId) =>
        MotorScenario.QueryAsync(_factory, db => db.Vouchers.AsNoTracking()
            .Include(voucher => voucher.Concession)
            .Where(voucher => voucher.CampaignId == campaignId)
            .ToListAsync());

    private Task<int> AuditCountAsync(Guid campaignId) =>
        MotorScenario.QueryAsync(_factory, db => db.AuditEntries.CountAsync(
            entry => entry.CampaignId == campaignId && entry.EventType == AuditEventTypes.VoucherIssued));

    private HttpClient Admin() =>
        _factory.CreateClient().WithBearer(TestAuth.CreateToken(_factory, Roles.Administrador));

    private HttpClient Gestor() => MotorScenario.User(_factory, Roles.Gestor);
}
