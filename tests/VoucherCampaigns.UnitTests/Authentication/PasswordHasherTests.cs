using VoucherCampaigns.Infrastructure.Authentication;

namespace VoucherCampaigns.UnitTests.Authentication;

public class PasswordHasherTests
{
    [Fact]
    public void DummyHash_RejectsAnyPassword_AndKeepsTheStoredFormat()
    {
        Assert.Equal(3, PasswordHasher.DummyHash.Split('.').Length);
        Assert.False(PasswordHasher.Verify("Senha123", PasswordHasher.DummyHash));
        Assert.False(PasswordHasher.Verify("qualquer", PasswordHasher.DummyHash));
    }

    [Fact]
    public void Verify_AcceptsTheMatchingPassword()
    {
        var stored = PasswordHasher.Hash("Senha123");

        Assert.True(PasswordHasher.Verify("Senha123", stored));
        Assert.False(PasswordHasher.Verify("outra", stored));
    }
}
