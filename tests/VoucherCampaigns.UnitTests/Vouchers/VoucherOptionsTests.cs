using VoucherCampaigns.Application.Vouchers;

namespace VoucherCampaigns.UnitTests.Vouchers;

public class VoucherOptionsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    [InlineData(VoucherOptions.MaxBatchIssuanceSeconds)]
    public void Validate_AcceptsTheBatchIntervalFromZeroToTheMaximum(int seconds)
    {
        new VoucherOptions { BatchIssuanceSeconds = seconds }.Validate();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(VoucherOptions.MaxBatchIssuanceSeconds + 1)]
    public void Validate_RefusesTheBatchIntervalOutOfRange(int seconds)
    {
        var exception = Assert.Throws<InvalidOperationException>(new VoucherOptions { BatchIssuanceSeconds = seconds }.Validate);

        Assert.Contains("Vouchers:BatchIssuanceSeconds", exception.Message);
    }

    [Fact]
    public void Defaults_TurnTheBatchJobOnEveryMinute()
    {
        Assert.Equal(60, new VoucherOptions().BatchIssuanceSeconds);
    }
}
