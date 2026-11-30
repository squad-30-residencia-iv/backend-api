using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VoucherCampaigns.Application.Vouchers;
using VoucherCampaigns.Domain.Vouchers;
using static VoucherCampaigns.IntegrationTests.Vouchers.MotorScenario;

namespace VoucherCampaigns.IntegrationTests.Vouchers;

/// <summary>
/// Depois do conflito de índice único, a tentativa perdida sai do contexto (spec GH-071, QUA-02): a próxima gravação da
/// mesma requisição (a recusa da concessão, a reavaliação do resgate) leva só o que foi adicionado depois.
/// </summary>
public class WriteConflictTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Concession_AfterAUniqueConflict_TheNextSaveWritesOnlyWhatWasAddedLater()
    {
        var scenario = await ApprovedCampaignAsync(factory);
        factory.Clock.UtcNow = Now;
        var granted = await GrantedAsync(Satellite(factory), Purchase(scenario.StoreId));

        var stored = await QueryAsync(factory, context =>
            context.Concessions.AsNoTracking().SingleAsync(concession => concession.Id == granted.ConcessionId));
        await using var scope = factory.Services.CreateAsyncScope();
        var concessions = scope.ServiceProvider.GetRequiredService<IConcessionRepository>();

        concessions.Add(Refused(stored, stored.TransactionId));
        Assert.False(await concessions.TrySaveChangesAsync(CancellationToken.None));

        var next = Refused(stored, $"TRX-{Guid.NewGuid():N}");
        concessions.Add(next);
        await concessions.SaveChangesAsync(CancellationToken.None);

        Assert.NotNull(await concessions.FindByTransactionAsync(stored.NetworkId, next.TransactionId, CancellationToken.None));
    }

    [Fact]
    public async Task Redemption_AfterAUniqueConflict_TheNextSaveWritesOnlyWhatWasAddedLater()
    {
        var scenario = await ApprovedCampaignAsync(factory);
        factory.Clock.UtcNow = Now;
        var satellite = Satellite(factory);
        var voucher = await AvailableVoucherAsync(satellite, scenario);
        var redeemed = await RedeemedAsync(satellite, Redeem(voucher.Id, scenario.StoreId));

        await using var scope = factory.Services.CreateAsyncScope();
        var redemptions = scope.ServiceProvider.GetRequiredService<IRedemptionRepository>();
        var stored = (await redemptions.FindAsync(redeemed.RedemptionId, CancellationToken.None))!;

        redemptions.Add(Copy(stored, stored.TransactionId));
        Assert.False(await redemptions.TrySaveChangesAsync(CancellationToken.None));

        var next = Copy(stored, $"RES-{Guid.NewGuid():N}");
        redemptions.Add(next);
        await redemptions.SaveChangesAsync(CancellationToken.None);

        Assert.NotNull(await redemptions.FindByTransactionAsync(stored.NetworkId, next.TransactionId, CancellationToken.None));
    }

    private static Concession Refused(Concession source, string transactionId) => new()
    {
        Id = Guid.CreateVersion7(),
        NetworkId = source.NetworkId,
        SatelliteAppId = source.SatelliteAppId,
        TransactionId = transactionId,
        CustomerDocument = source.CustomerDocument,
        EstablishmentId = source.EstablishmentId,
        Channel = source.Channel,
        TotalAmount = source.TotalAmount,
        ItemCount = source.ItemCount,
        RequestedAt = source.RequestedAt,
        Status = ConcessionStatus.NotGranted,
        Refusal = ConcessionRefusal.NoCampaignMatched
    };

    private static Redemption Copy(Redemption source, string transactionId) => new()
    {
        Id = Guid.CreateVersion7(),
        NetworkId = source.NetworkId,
        SatelliteAppId = source.SatelliteAppId,
        VoucherId = source.VoucherId,
        CampaignId = source.CampaignId,
        TransactionId = transactionId,
        CustomerDocument = source.CustomerDocument,
        EstablishmentId = source.EstablishmentId,
        Channel = source.Channel,
        TotalAmount = source.TotalAmount,
        DiscountAmount = source.DiscountAmount,
        ItemCount = source.ItemCount,
        RedeemedAt = source.RedeemedAt,
        Status = RedemptionStatus.Reversed,
        ReversedAt = source.RedeemedAt
    };
}
