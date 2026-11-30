using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Application.Campaigns;
using VoucherCampaigns.Application.Vouchers;
using VoucherCampaigns.Domain.Audit;
using VoucherCampaigns.Domain.Campaigns;
using VoucherCampaigns.Domain.Vouchers;
using VoucherCampaigns.Infrastructure.Persistence;
using VoucherCampaigns.Infrastructure.Persistence.Seed;
using VoucherCampaigns.IntegrationTests.Campaigns;
using static VoucherCampaigns.IntegrationTests.Vouchers.MotorScenario;

namespace VoucherCampaigns.IntegrationTests.Vouchers;

/// <summary>
/// Emissão do lote na virada da vigência (spec GH-079). O job fica desligado nos testes; a emissão é chamada direto, com o
/// relógio da Api: a campanha é aprovada em 28/09 (agendada) e a vigência da <see cref="ReadyCampaign"/> começa em 01/10.
/// </summary>
public class BatchIssuanceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Route = ReadyCampaign.Route;

    [Fact]
    public async Task StartOfThePeriod_IssuesAvailableVouchersForTheUnionOfTheGroups()
    {
        var shared = TestCpf.New();
        var first = await NewGroupAsync(TestCpf.New(), shared);
        var second = await NewGroupAsync(shared, TestCpf.New());
        var scenario = await BatchCampaignAsync([first, second], perCustomer: 2);

        factory.Clock.UtcNow = Setup;
        var beforeStart = await IssueAsync(scenario.CampaignId);
        factory.Clock.UtcNow = ReadyCampaign.StartsAt;
        var result = await IssueAsync(scenario.CampaignId);

        Assert.Equal(BatchIssueOutcome.NotActive, beforeStart.Outcome);
        Assert.Equal(new BatchIssueResult(BatchIssueOutcome.Completed, 3, 6), result);

        var vouchers = await VouchersAsync(scenario.CampaignId);
        Assert.Equal(6, vouchers.Count);
        Assert.Equal(3, vouchers.Select(voucher => voucher.CustomerDocument).Distinct().Count());
        Assert.All(vouchers, voucher =>
        {
            Assert.Equal(VoucherStatus.Available, voucher.Status);
            Assert.Null(voucher.ConcessionId);
            Assert.Null(voucher.EstablishmentId);
            Assert.Null(voucher.Channel);
            Assert.Equal(ReadyCampaign.StartsAt.UtcDateTime, voucher.IssuedAt);
            Assert.Equal(ReadyCampaign.StartsAt.UtcDateTime.AddDays(30), voucher.ValidUntil);
        });

        var campaign = await StoredCampaignAsync(factory, scenario.CampaignId);
        Assert.Equal(6, campaign.IssuedVouchers);
        Assert.Equal(0, campaign.ReservedVouchers);
        Assert.Equal(ReadyCampaign.StartsAt.UtcDateTime, campaign.BatchIssuedAt);

        var audit = await QueryAsync(factory, db => db.AuditEntries.SingleAsync(
            entry => entry.CampaignId == scenario.CampaignId && entry.EventType == AuditEventTypes.CampaignBatchIssued));
        Assert.Equal(AuditActorType.System, audit.ActorType);
        Assert.Equal("""{"customers":3,"issued":6,"soldOut":false}""", audit.Payload);
        var issuedEvents = await QueryAsync(factory, db => db.VoucherEvents
            .CountAsync(entry => entry.EventType == VoucherEventTypes.Issued && db.Vouchers.Any(voucher => voucher.Id == entry.VoucherId && voucher.CampaignId == scenario.CampaignId)));
        Assert.Equal(6, issuedEvents);
    }

    [Fact]
    public async Task SecondPass_DoesNotDuplicate_EvenWithoutTheEndMark()
    {
        var scenario = await BatchCampaignAsync([await NewGroupAsync(TestCpf.New(), TestCpf.New())], perCustomer: 1);
        factory.Clock.UtcNow = ReadyCampaign.StartsAt;

        await IssueDueAsync();
        await IssueDueAsync();
        var afterTwoJobs = (await VouchersAsync(scenario.CampaignId)).Count;

        // Passagem interrompida antes de gravar o fim: a recontagem por CPF sob a trava não emite de novo (D-1).
        await QueryAsync(factory, db => db.Campaigns.Where(campaign => campaign.Id == scenario.CampaignId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(campaign => campaign.BatchIssuedAt, (DateTime?)null)));
        var retried = await IssueAsync(scenario.CampaignId);

        Assert.Equal(2, afterTwoJobs);
        Assert.Equal(new BatchIssueResult(BatchIssueOutcome.Completed, 2, 0), retried);
        Assert.Equal(2, (await VouchersAsync(scenario.CampaignId)).Count);
        Assert.Equal(2, (await StoredCampaignAsync(factory, scenario.CampaignId)).IssuedVouchers);
    }

    [Fact]
    public async Task CustomersAboveTheCap_StopAtTheTotalAndMarkSoldOut()
    {
        var group = await NewGroupAsync(TestCpf.New(), TestCpf.New());
        var scenario = await BatchCampaignAsync([group], perCustomer: 1, total: 3);
        // O grupo cresceu depois da aprovação: a união passa do teto (a foto dos CPFs é a da emissão, D-4).
        await SetMembersAsync(group, TestCpf.New(), TestCpf.New(), TestCpf.New(), TestCpf.New());
        factory.Clock.UtcNow = ReadyCampaign.StartsAt;

        var result = await IssueAsync(scenario.CampaignId);

        Assert.Equal(new BatchIssueResult(BatchIssueOutcome.SoldOut, 4, 3), result);
        var campaign = await StoredCampaignAsync(factory, scenario.CampaignId);
        Assert.Equal(3, campaign.IssuedVouchers);
        Assert.NotNull(campaign.BatchIssuedAt);
        Assert.Equal(3, (await VouchersAsync(scenario.CampaignId)).Count);
    }

    [Fact]
    public async Task PdvPurchase_DoesNotGrantInABatchCampaign_ButStillGrantsInAnAutomaticOne()
    {
        var customer = TestCpf.New();
        var batch = await BatchCampaignAsync([await NewGroupAsync(customer)], perCustomer: 1);
        var automatic = await ApprovedCampaignAsync(factory);
        factory.Clock.UtcNow = Now;
        await IssueAsync(batch.CampaignId);
        var satellite = Satellite(factory);

        await NotGrantedAsync(satellite, Purchase(batch.StoreId, document: customer), "NoCampaignMatched");
        var granted = await GrantedAsync(satellite, Purchase(automatic.StoreId, document: customer));

        Assert.Equal(automatic.CampaignId, granted.Voucher!.CampaignId);
        Assert.Single(await VouchersAsync(batch.CampaignId));
    }

    [Fact]
    public async Task SatelliteCampaignList_StillShowsTheBatchCampaign_FlaggedAndWithoutAttributes()
    {
        var batch = await BatchCampaignAsync([await NewGroupAsync(TestCpf.New())], perCustomer: 1);
        var automatic = await ApprovedCampaignAsync(factory);
        factory.Clock.UtcNow = Now;

        var listed = await Satellite(factory).GetFromJsonAsync<JsonElement>(SatelliteCampaignsRoute);
        var batchEntry = listed.EnumerateArray().Single(entry => entry.GetProperty("id").GetGuid() == batch.CampaignId);
        var automaticEntry = listed.EnumerateArray().Single(entry => entry.GetProperty("id").GetGuid() == automatic.CampaignId);

        Assert.True(batchEntry.GetProperty("batch").GetBoolean());
        Assert.Empty(batchEntry.GetProperty("requiredAttributes").EnumerateArray());
        Assert.Empty(batchEntry.GetProperty("historyWindows").EnumerateArray());
        Assert.False(automaticEntry.GetProperty("batch").GetBoolean());
    }

    [Theory]
    [InlineData("pause")]
    [InlineData("end")]
    [InlineData("cancel")]
    public async Task PausedEndedOrCancelledBeforeTheJob_DoesNotIssue(string action)
    {
        var scenario = await BatchCampaignAsync([await NewGroupAsync(TestCpf.New())], perCustomer: 1);
        factory.Clock.UtcNow = Now;
        var body = action == "cancel" ? JsonContent.Create(new { reason = "Campanha suspensa pela rede." }) : null;
        (await User(factory, Roles.Gestor).PostAsync($"{Route}/{scenario.CampaignId}/{action}", body)).EnsureSuccessStatusCode();

        await IssueDueAsync();
        var result = await IssueAsync(scenario.CampaignId);

        Assert.Equal(BatchIssueOutcome.NotActive, result.Outcome);
        Assert.Empty(await VouchersAsync(scenario.CampaignId));
    }

    [Fact]
    public async Task ApprovalAlreadyInForce_IssuesRightAway()
    {
        var group = await NewGroupAsync(TestCpf.New(), TestCpf.New());
        factory.Clock.UtcNow = Setup;
        var analista = User(factory);
        var id = await ReadyCampaign.CreateAsync(analista);
        await ConfigureBatchAsync(analista, id, [group], perCustomer: 1, total: 100);
        (await analista.PostAsync($"{Route}/{id}/submit", null)).EnsureSuccessStatusCode();
        factory.Clock.UtcNow = Now;

        var approved = await User(factory, Roles.Gestor).PostAsync($"{Route}/{id}/approve", null);

        approved.EnsureSuccessStatusCode();
        var body = (await approved.Content.ReadFromJsonAsync<CampaignResponse>())!;
        Assert.Equal("Active", body.Status);
        Assert.Equal(2, body.IssuedVouchers);
        Assert.Equal(2, (await VouchersAsync(id)).Count);
        Assert.NotNull((await StoredCampaignAsync(factory, id)).BatchIssuedAt);
    }

    [Fact]
    public async Task BatchVoucher_IsRedeemed_ShowsInPortalAndReport_AndCancellationVoidsTheRest()
    {
        var redeemer = TestCpf.New();
        var keeper = TestCpf.New();
        var scenario = await BatchCampaignAsync([await NewGroupAsync(redeemer, keeper)], perCustomer: 1);
        factory.Clock.UtcNow = Now;
        await IssueAsync(scenario.CampaignId);
        var satellite = Satellite(factory);

        var listed = await satellite.GetFromJsonAsync<List<VoucherResponseDto>>($"/api/v1/satellite/customers/{redeemer}/vouchers");
        var voucher = Assert.Single(listed!, item => item.CampaignId == scenario.CampaignId);
        Assert.Null(voucher.ConcessionId);
        Assert.Null(voucher.TransactionId);
        Assert.Equal("Available", voucher.Status);

        var redeemed = await RedeemedAsync(satellite, Redeem(voucher.Id, scenario.StoreId, document: redeemer));
        Assert.Equal("Redeemed", redeemed.Voucher.Status);

        var detail = await User(factory).GetFromJsonAsync<JsonElement>($"/api/v1/vouchers/{voucher.Id}");
        var scope = detail.GetProperty("scope").EnumerateArray().Select(item => item.GetProperty("value").GetString()).ToList();
        Assert.Contains("Emissão em lote", scope);

        var report = await User(factory, Roles.Gestor).GetAsync($"/api/v1/reports/overview?networkId={DemoDataSeeder.NetworkId}");
        report.EnsureSuccessStatusCode();

        (await User(factory, Roles.Gestor).PostAsJsonAsync($"{Route}/{scenario.CampaignId}/cancel", new { reason = "Campanha suspensa pela rede." }))
            .EnsureSuccessStatusCode();
        var statuses = (await VouchersAsync(scenario.CampaignId)).ToDictionary(item => item.CustomerDocument, item => item.Status);
        Assert.Equal(VoucherStatus.Redeemed, statuses[redeemer]);
        Assert.Equal(VoucherStatus.Cancelled, statuses[keeper]);
    }

    private async Task<Scenario> BatchCampaignAsync(Guid[] groupIds, int perCustomer, int total = 100) =>
        await ApprovedCampaignAsync(factory, (analista, id) => ConfigureBatchAsync(analista, id, groupIds, perCustomer, total));

    private static async Task ConfigureBatchAsync(HttpClient analista, Guid id, Guid[] groupIds, int perCustomer, int total)
    {
        (await analista.PutAsJsonAsync($"{Route}/{id}/quantities", new { totalVoucherLimit = total, perCustomerVoucherLimit = perCustomer }))
            .EnsureSuccessStatusCode();
        (await analista.PutAsJsonAsync($"{Route}/{id}/customer-groups", new { groupIds })).EnsureSuccessStatusCode();
    }

    private async Task<Guid> NewGroupAsync(params string[] documents)
    {
        var created = await User(factory, Roles.Administrador).PostAsJsonAsync(
            "/api/v1/customer-groups", new { networkId = DemoDataSeeder.NetworkId, name = $"Lote {Guid.NewGuid():N}" });
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await SetMembersAsync(id, documents);

        return id;
    }

    private async Task SetMembersAsync(Guid groupId, params string[] documents) =>
        (await User(factory, Roles.Administrador).PutAsJsonAsync($"/api/v1/customer-groups/{groupId}/members", new { documents }))
            .EnsureSuccessStatusCode();

    private async Task<BatchIssueResult> IssueAsync(Guid campaignId)
    {
        await using var scope = factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IBatchIssuer>()
            .IssueAsync(campaignId, factory.Clock.GetUtcNow().UtcDateTime, CancellationToken.None);
    }

    private async Task<int> IssueDueAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IBatchIssuer>()
            .IssueDueAsync(factory.Clock.GetUtcNow().UtcDateTime, CancellationToken.None);
    }

    private Task<List<Voucher>> VouchersAsync(Guid campaignId) =>
        QueryAsync(factory, db => db.Vouchers.AsNoTracking().Where(voucher => voucher.CampaignId == campaignId).ToListAsync());
}
