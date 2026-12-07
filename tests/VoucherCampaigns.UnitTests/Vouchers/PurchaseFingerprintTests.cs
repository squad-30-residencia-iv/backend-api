using VoucherCampaigns.Application.Vouchers;
using VoucherCampaigns.Domain.Common;
using VoucherCampaigns.Domain.Organization;
using VoucherCampaigns.Domain.Vouchers;

namespace VoucherCampaigns.UnitTests.Vouchers;

/// <summary>Impressão do pedido da concessão e do resgate (spec GH-097, SEC-23).</summary>
public class PurchaseFingerprintTests
{
    private static readonly Guid Store = Guid.Parse("0199e3a0-0000-7000-8000-000000000201");

    private static ParsedPurchase Purchase(
        string document = "12345678901",
        Guid? store = null,
        ChannelType channel = ChannelType.Physical,
        decimal total = 200m,
        params ParsedItem[] items) =>
        new("TRX-1", document, store ?? Store, channel, total,
            items.Length == 0 ? [new ParsedItem("MOD-001", 1, 150m), new ParsedItem("AVULSO-1", 2, 25m)] : items);

    [Fact]
    public void Concession_IsAStableLowercaseSha256()
    {
        var hash = PurchaseFingerprint.ForConcession(Purchase(), 3);

        Assert.Equal(64, hash.Length);
        Assert.Matches("^[0-9a-f]{64}$", hash);
        Assert.Equal(hash, PurchaseFingerprint.ForConcession(Purchase(), 3));
    }

    [Fact]
    public void ItemOrder_CodeCase_AndPriceScale_DoNotChangeTheFingerprint()
    {
        var original = PurchaseFingerprint.ForConcession(Purchase(), null);
        var reordered = PurchaseFingerprint.ForConcession(
            Purchase(total: 200.00m, items: [new ParsedItem("avulso-1", 2, 25.0m), new ParsedItem("Mod-001", 1, 150.00m)]), null);

        Assert.Equal(original, reordered);
    }

    public static TheoryData<ParsedPurchase, int?> Changed => new()
    {
        { Purchase(document: "98765432100"), 3 },
        { Purchase(store: Guid.NewGuid()), 3 },
        { Purchase(channel: ChannelType.Virtual), 3 },
        { Purchase(total: 200.01m), 3 },
        { Purchase(items: [new ParsedItem("MOD-001", 2, 150m), new ParsedItem("AVULSO-1", 2, 25m)]), 3 },
        { Purchase(items: [new ParsedItem("MOD-001", 1, 149.99m), new ParsedItem("AVULSO-1", 2, 25m)]), 3 },
        { Purchase(items: [new ParsedItem("MOD-002", 1, 150m), new ParsedItem("AVULSO-1", 2, 25m)]), 3 },
        { Purchase(items: [new ParsedItem("MOD-001", 1, 150m)]), 3 },
        { Purchase(), 4 },
        { Purchase(), null }
    };

    [Theory]
    [MemberData(nameof(Changed))]
    public void AnyPurchaseChange_ChangesTheConcessionFingerprint(ParsedPurchase changed, int? purchaseCount)
    {
        Assert.NotEqual(PurchaseFingerprint.ForConcession(Purchase(), 3), PurchaseFingerprint.ForConcession(changed, purchaseCount));
    }

    [Fact]
    public void Redemption_DependsOnTheVoucher_AndDiffersFromTheConcession()
    {
        var voucher = Guid.NewGuid();
        var redemption = PurchaseFingerprint.ForRedemption(Purchase(), voucher);

        Assert.Equal(redemption, PurchaseFingerprint.ForRedemption(Purchase(), voucher));
        Assert.NotEqual(redemption, PurchaseFingerprint.ForRedemption(Purchase(), Guid.NewGuid()));
        Assert.NotEqual(redemption, PurchaseFingerprint.ForConcession(Purchase(), null));
    }

    [Fact]
    public void EnsureSame_AcceptsTheSameHashAndOldRowsWithoutHash_AndRefusesAnotherOne()
    {
        var hash = PurchaseFingerprint.ForConcession(Purchase(), null);

        PurchaseFingerprint.EnsureSame(hash, hash);
        PurchaseFingerprint.EnsureSame(null, hash);
        var refused = Assert.Throws<BusinessRuleException>(() =>
            PurchaseFingerprint.EnsureSame(hash, PurchaseFingerprint.ForConcession(Purchase(total: 1m), null)));

        Assert.Equal(ConcessionErrors.PayloadMismatchCode, refused.Code);
    }
}
