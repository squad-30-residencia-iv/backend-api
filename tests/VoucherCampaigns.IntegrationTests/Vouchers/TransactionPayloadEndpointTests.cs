using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VoucherCampaigns.Infrastructure.Persistence;
using VoucherCampaigns.IntegrationTests.Authentication;
using static VoucherCampaigns.IntegrationTests.Vouchers.MotorScenario;

namespace VoucherCampaigns.IntegrationTests.Vouchers;

/// <summary>
/// Repetição da transação com outro pedido (spec GH-097, SEC-23): a concessão e o resgate devolvem a decisão original só
/// com o mesmo pedido; com outro, <c>422 TRANSACTION_PAYLOAD_MISMATCH</c>, sem gravar nada.
/// </summary>
public class TransactionPayloadEndpointTests : IClassFixture<ApiFactory>
{
    private const string MismatchCode = "TRANSACTION_PAYLOAD_MISMATCH";
    private readonly ApiFactory _factory;
    private readonly string _document = TestCpf.New();

    public TransactionPayloadEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Clock.UtcNow = Now;
    }

    private static object[] Cart(string firstCode = "MOD-001") =>
    [
        new { productCode = firstCode, quantity = 1, unitPrice = 150m },
        new { productCode = "AVULSO-1", quantity = 2, unitPrice = 25m }
    ];

    [Fact]
    public async Task Concession_RepeatedWithTheSamePurchase_ReturnsTheOriginal_EvenWithItemsReorderedAndOtherCustomerAttributes()
    {
        var scenario = await ApprovedCampaignAsync(_factory);
        var satellite = Satellite(_factory);
        var transactionId = $"TRX-{Guid.NewGuid():N}";
        var original = await GrantedAsync(satellite, Purchase(scenario.StoreId, transactionId, _document, items: Cart()));

        // Mesma compra: linhas em outra ordem, código em minúsculas e atributos do público diferentes (GH-047).
        var reordered = await GrantedAsync(satellite, new
        {
            transactionId,
            customer = new { document = _document, birthDate = "1990-05-01", state = "SP", loyaltyMember = true },
            establishmentId = scenario.StoreId,
            channel = "Physical",
            totalAmount = 200.00m,
            items = new object[]
            {
                new { productCode = "AVULSO-1", quantity = 2, unitPrice = 25.0m },
                new { productCode = "mod-001", quantity = 1, unitPrice = 150m }
            }
        });

        Assert.Equal(original.ConcessionId, reordered.ConcessionId);
        Assert.Equal(original.Voucher!.Id, reordered.Voucher!.Id);
    }

    public static TheoryData<string> ChangedPurchases => ["total", "document", "item", "quantity", "price", "purchaseCount", "store"];

    [Theory]
    [MemberData(nameof(ChangedPurchases))]
    public async Task Concession_RepeatedWithAnotherPurchase_Returns422_AndKeepsOnlyTheOriginal(string change)
    {
        var scenario = await ApprovedCampaignAsync(_factory);
        var satellite = Satellite(_factory);
        var transactionId = $"TRX-{Guid.NewGuid():N}";
        await GrantedAsync(satellite, Purchase(scenario.StoreId, transactionId, _document, items: Cart(), customerPurchaseCount: 3));
        var otherStore = change == "store" ? await NewStoreAsync(_factory) : scenario.StoreId;

        var changed = change switch
        {
            "total" => Purchase(scenario.StoreId, transactionId, _document, totalAmount: 210m, items: Cart(), customerPurchaseCount: 3),
            "document" => Purchase(scenario.StoreId, transactionId, TestCpf.New(), items: Cart(), customerPurchaseCount: 3),
            "item" => Purchase(scenario.StoreId, transactionId, _document, items: Cart("MOD-002"), customerPurchaseCount: 3),
            "quantity" => Purchase(scenario.StoreId, transactionId, _document, items:
                [new { productCode = "MOD-001", quantity = 2, unitPrice = 150m }, new { productCode = "AVULSO-1", quantity = 2, unitPrice = 25m }],
                customerPurchaseCount: 3),
            "price" => Purchase(scenario.StoreId, transactionId, _document, items:
                [new { productCode = "MOD-001", quantity = 1, unitPrice = 149.99m }, new { productCode = "AVULSO-1", quantity = 2, unitPrice = 25m }],
                customerPurchaseCount: 3),
            "purchaseCount" => Purchase(scenario.StoreId, transactionId, _document, items: Cart(), customerPurchaseCount: 4),
            _ => Purchase(otherStore, transactionId, _document, items: Cart(), customerPurchaseCount: 3)
        };

        var (response, _) = await GrantAsync(satellite, changed);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(MismatchCode, (await TestAuth.ReadProblemAsync(response)).GetProperty("code").GetString());
        Assert.Equal(1, await QueryAsync(_factory, db => db.Concessions.CountAsync(c => c.TransactionId == transactionId)));
    }

    [Fact]
    public async Task Concession_NotGranted_IsAlsoComparedOnRepeat()
    {
        var satellite = Satellite(_factory);
        var store = await NewStoreAsync(_factory);
        var transactionId = $"TRX-{Guid.NewGuid():N}";
        await NotGrantedAsync(satellite, Purchase(store, transactionId, _document), "NoCampaignMatched");

        var same = await NotGrantedAsync(satellite, Purchase(store, transactionId, _document), "NoCampaignMatched");
        var (other, _) = await GrantAsync(satellite, Purchase(store, transactionId, _document, totalAmount: 300m));

        Assert.Equal(transactionId, same.TransactionId);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, other.StatusCode);
    }

    [Fact]
    public async Task Concession_RecordedBeforeTheFingerprint_IsNotCompared()
    {
        var scenario = await ApprovedCampaignAsync(_factory);
        var satellite = Satellite(_factory);
        var transactionId = $"TRX-{Guid.NewGuid():N}";
        var original = await GrantedAsync(satellite, Purchase(scenario.StoreId, transactionId, _document));
        Assert.NotNull(await QueryAsync(_factory, db => db.Concessions.Where(c => c.Id == original.ConcessionId).Select(c => c.RequestHash).SingleAsync()));

        await ClearHashAsync(db => db.Concessions.Where(c => c.Id == original.ConcessionId).ExecuteUpdateAsync(s => s.SetProperty(c => c.RequestHash, (string?)null)));

        var repeated = await GrantedAsync(satellite, Purchase(scenario.StoreId, transactionId, _document, totalAmount: 999m));
        Assert.Equal(original.ConcessionId, repeated.ConcessionId);
    }

    [Fact]
    public async Task Redemption_RepeatedWithTheSamePurchase_ReturnsTheOriginal_AndWithAnotherCart_Returns422()
    {
        var scenario = await ApprovedCampaignAsync(_factory);
        var satellite = Satellite(_factory);
        var voucher = await AvailableVoucherAsync(satellite, scenario, _document);
        var transactionId = $"TRX-{Guid.NewGuid():N}";

        var redeemed = await RedeemedAsync(satellite, Redeem(voucher.Id, scenario.StoreId, transactionId, _document, items: Cart()));
        var repeated = await RedeemedAsync(satellite, Redeem(voucher.Id, scenario.StoreId, transactionId, _document, items: [.. Cart().Reverse()]));
        var (changed, _) = await RedeemAsync(satellite, Redeem(voucher.Id, scenario.StoreId, transactionId, _document, totalAmount: 250m, items: Cart()));

        Assert.Equal(redeemed.RedemptionId, repeated.RedemptionId);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, changed.StatusCode);
        Assert.Equal(MismatchCode, (await TestAuth.ReadProblemAsync(changed)).GetProperty("code").GetString());
        Assert.Equal(1, await QueryAsync(_factory, db => db.Redemptions.CountAsync(r => r.TransactionId == transactionId)));
    }

    [Fact]
    public async Task Redemption_RecordedBeforeTheFingerprint_IsNotCompared()
    {
        var scenario = await ApprovedCampaignAsync(_factory);
        var satellite = Satellite(_factory);
        var voucher = await AvailableVoucherAsync(satellite, scenario, _document);
        var transactionId = $"TRX-{Guid.NewGuid():N}";
        var redeemed = await RedeemedAsync(satellite, Redeem(voucher.Id, scenario.StoreId, transactionId, _document));

        await ClearHashAsync(db => db.Redemptions.Where(r => r.Id == redeemed.RedemptionId).ExecuteUpdateAsync(s => s.SetProperty(r => r.RequestHash, (string?)null)));

        var repeated = await RedeemedAsync(satellite, Redeem(voucher.Id, scenario.StoreId, transactionId, _document, totalAmount: 250m));
        Assert.Equal(redeemed.RedemptionId, repeated.RedemptionId);
    }

    private async Task ClearHashAsync(Func<AppDbContext, Task<int>> update)
    {
        using var scope = _factory.Services.CreateScope();
        Assert.Equal(1, await update(scope.ServiceProvider.GetRequiredService<AppDbContext>()));
    }
}
