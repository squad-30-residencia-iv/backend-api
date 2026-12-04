using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Application.Common;
using VoucherCampaigns.Application.Identity;
using VoucherCampaigns.Domain.Common;
using VoucherCampaigns.Domain.Organization;
using VoucherCampaigns.Infrastructure.Authentication;
using VoucherCampaigns.Infrastructure.Persistence;
using VoucherCampaigns.Infrastructure.Persistence.Repositories;

namespace VoucherCampaigns.UnitTests.Identity;

public class SatelliteAppManagementServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;
    private readonly FixedTimeProvider _timeProvider = new(new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero));
    private readonly SatelliteAppManagementService _service;
    private readonly Guid _networkId = Guid.NewGuid();
    private readonly RecordingAppStatus _appStatus = new();

    public SatelliteAppManagementServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();
        // O cadastro exige a rede existente e ativa (spec GH-071, QUA-01).
        _context.Networks.Add(new Network { Id = _networkId, Name = "Rede de teste" });
        _context.SaveChanges();

        // O serviço fica na Application e fala com as portas (spec GH-095, QUA-04); aqui, as implementações reais em SQLite.
        _service = new SatelliteAppManagementService(
            new SatelliteAppRepository(_context), new SatelliteSecretGenerator(), _timeProvider, _appStatus);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task CreateAsync_WithValidData_CreatesAppAndReturnsSecretOnce()
    {
        var request = new CreateSatelliteAppRequest(
            "PDV Central",
            "PDV-001",
            _networkId,
            ["campaign:read", "voucher:redeem"]);

        var response = await _service.CreateAsync(request, CancellationToken.None);

        Assert.NotNull(response.ClientSecret);
        Assert.StartsWith("sec_", response.ClientSecret);
        Assert.True(response.ClientSecret.Length >= 32);

        Assert.Equal("PDV Central", response.App.Name);
        Assert.Equal("pdv-001", response.App.ClientId);
        Assert.Equal(_networkId, response.App.NetworkId);
        Assert.True(response.App.IsActive);
        Assert.True(response.App.Active);
        Assert.Contains(SatelliteScopes.ReadCampaigns, response.App.Scopes);
        Assert.Contains(SatelliteScopes.RedeemVouchers, response.App.Scopes);

        var stored = await _context.SatelliteApps.SingleAsync(a => a.ClientId == "pdv-001");
        Assert.DoesNotContain(response.ClientSecret, stored.SecretHash);
    }

    [Fact]
    public async Task CreateAsync_WithDuplicateClientId_ThrowsBusinessRuleException()
    {
        var request1 = new CreateSatelliteAppRequest("App 1", "pdv-duplicate", _networkId, [SatelliteScopes.ReadCampaigns]);
        await _service.CreateAsync(request1, CancellationToken.None);

        var request2 = new CreateSatelliteAppRequest("App 2", "PDV-DUPLICATE", _networkId, [SatelliteScopes.IssueVouchers]);

        var exception = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _service.CreateAsync(request2, CancellationToken.None));

        Assert.Equal(SatelliteAppErrors.ClientIdTakenCode, exception.Code);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownNetwork_ThrowsNetworkNotFound()
    {
        var request = new CreateSatelliteAppRequest("App", "pdv-sem-rede", Guid.NewGuid(), [SatelliteScopes.ReadCampaigns]);

        var exception = await Assert.ThrowsAsync<BusinessRuleException>(() => _service.CreateAsync(request, CancellationToken.None));

        Assert.Equal(SatelliteAppErrors.NetworkNotFoundCode, exception.Code);
        Assert.False(await _context.SatelliteApps.AnyAsync());
    }

    [Fact]
    public async Task CreateAsync_WithInactiveNetwork_ThrowsNetworkInactive()
    {
        var inactive = new Network { Name = "Rede inativa", IsActive = false };
        _context.Networks.Add(inactive);
        await _context.SaveChangesAsync();
        var request = new CreateSatelliteAppRequest("App", "pdv-rede-inativa", inactive.Id, [SatelliteScopes.ReadCampaigns]);

        var exception = await Assert.ThrowsAsync<BusinessRuleException>(() => _service.CreateAsync(request, CancellationToken.None));

        Assert.Equal(SatelliteAppErrors.NetworkInactiveCode, exception.Code);
        Assert.False(await _context.SatelliteApps.AnyAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateAsync_WithInvalidName_ThrowsRequestValidationException(string name)
    {
        var request = new CreateSatelliteAppRequest(name, "pdv-01", _networkId, [SatelliteScopes.ReadCampaigns]);

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            _service.CreateAsync(request, CancellationToken.None));

        // Campo em PascalCase, como no resto da API (spec GH-095, D-4).
        Assert.Equal("Name", exception.Field);
        Assert.Equal(SatelliteAppContract.NameRequired, exception.Message);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyNetworkId_ThrowsRequestValidationException()
    {
        var request = new CreateSatelliteAppRequest("App", "pdv-01", Guid.Empty, [SatelliteScopes.ReadCampaigns]);

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            _service.CreateAsync(request, CancellationToken.None));

        Assert.Equal("NetworkId", exception.Field);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownScope_ThrowsRequestValidationException()
    {
        var request = new CreateSatelliteAppRequest("App", "pdv-01", _networkId, ["unknown:scope"]);

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            _service.CreateAsync(request, CancellationToken.None));

        Assert.Equal("Scopes", exception.Field);
        Assert.Equal(SatelliteAppContract.ScopeInvalid, exception.Message);
    }

    [Fact]
    public async Task UnknownApp_RespondsNotFound_OnReadAndOnEveryChange()
    {
        var unknown = Guid.NewGuid();

        await Assert.ThrowsAsync<ResourceNotFoundException>(() => _service.GetByIdAsync(unknown, CancellationToken.None));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            _service.UpdateAsync(unknown, new("Nome", [SatelliteScopes.ReadCampaigns]), CancellationToken.None));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => _service.DeactivateAsync(unknown, CancellationToken.None));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => _service.RotateSecretAsync(unknown, CancellationToken.None));
        Assert.Empty(_appStatus.Forgotten);
    }

    [Fact]
    public async Task GetByNetworkAsync_ReturnsOnlyAppsOfGivenNetwork()
    {
        var otherNetwork = Guid.NewGuid();
        _context.Networks.Add(new Network { Id = otherNetwork, Name = "Outra rede" });
        await _context.SaveChangesAsync();
        await _service.CreateAsync(new("App 1", "app-1", _networkId, [SatelliteScopes.ReadCampaigns]), CancellationToken.None);
        await _service.CreateAsync(new("App 2", "app-2", otherNetwork, [SatelliteScopes.ReadCampaigns]), CancellationToken.None);

        var list = await _service.GetByNetworkAsync(_networkId, null, null, CancellationToken.None);

        var single = Assert.Single(list.Items);
        Assert.Equal("app-1", single.ClientId);
        Assert.Equal(1, list.Total);
    }

    [Fact]
    public async Task UpdateAsync_UpdatesNameAndScopes()
    {
        var created = await _service.CreateAsync(
            new("Nome Antigo", "app-update", _networkId, [SatelliteScopes.ReadCampaigns]), CancellationToken.None);

        var updated = await _service.UpdateAsync(
            created.App.Id,
            new("Nome Novo", [SatelliteScopes.IssueVouchers, SatelliteScopes.RedeemVouchers]),
            CancellationToken.None);

        Assert.Equal("Nome Novo", updated.Name);
        Assert.Equal("app-update", updated.ClientId);
        Assert.Equal(_networkId, updated.NetworkId);
        Assert.DoesNotContain(SatelliteScopes.ReadCampaigns, updated.Scopes);
        Assert.Contains(SatelliteScopes.IssueVouchers, updated.Scopes);
        Assert.Contains(SatelliteScopes.RedeemVouchers, updated.Scopes);
    }

    [Fact]
    public async Task DeactivateAsync_SetsIsActiveFalse()
    {
        var created = await _service.CreateAsync(
            new("App Deactivate", "app-deact", _networkId, [SatelliteScopes.ReadCampaigns]), CancellationToken.None);

        var deactivated = await _service.DeactivateAsync(created.App.Id, CancellationToken.None);

        Assert.False(deactivated.IsActive);
        Assert.False(deactivated.Active);

        var stored = await _context.SatelliteApps.FindAsync(created.App.Id);
        Assert.False(stored!.IsActive);
    }

    [Fact]
    public async Task RotateSecretAsync_GeneratesNewSecretAndUpdatesHash()
    {
        var created = await _service.CreateAsync(
            new("App Rotate", "app-rot", _networkId, [SatelliteScopes.ReadCampaigns]), CancellationToken.None);

        var storedBefore = await _context.SatelliteApps.AsNoTracking().SingleAsync(a => a.Id == created.App.Id);

        var rotated = await _service.RotateSecretAsync(created.App.Id, CancellationToken.None);

        Assert.NotNull(rotated.ClientSecret);
        Assert.NotEqual(created.ClientSecret, rotated.ClientSecret);

        var storedAfter = await _context.SatelliteApps.AsNoTracking().SingleAsync(a => a.Id == created.App.Id);
        Assert.NotEqual(storedBefore.SecretHash, storedAfter.SecretHash);
    }

    [Fact]
    public async Task Deactivate_RotateAndScopeChange_ChangeTheStamp_ButARenameDoesNot()
    {
        // SEC-03 (spec GH-071, D-1): o token emitido antes leva o carimbo antigo e deixa de valer.
        var created = await _service.CreateAsync(
            new("App Carimbo", "app-stamp", _networkId, [SatelliteScopes.ReadCampaigns]), CancellationToken.None);
        var stamps = new List<string> { await StampAsync(created.App.Id) };

        await _service.UpdateAsync(created.App.Id, new("Outro nome", [SatelliteScopes.ReadCampaigns]), CancellationToken.None);
        Assert.Equal(stamps[^1], await StampAsync(created.App.Id));

        await _service.UpdateAsync(created.App.Id, new("Outro nome", [SatelliteScopes.IssueVouchers]), CancellationToken.None);
        stamps.Add(await StampAsync(created.App.Id));
        await _service.RotateSecretAsync(created.App.Id, CancellationToken.None);
        stamps.Add(await StampAsync(created.App.Id));
        await _service.DeactivateAsync(created.App.Id, CancellationToken.None);
        stamps.Add(await StampAsync(created.App.Id));

        Assert.Equal(stamps.Count, stamps.Distinct().Count());
        Assert.All(_appStatus.Forgotten, id => Assert.Equal(created.App.Id, id));
        Assert.Equal(4, _appStatus.Forgotten.Count);
    }

    private async Task<string> StampAsync(Guid id) =>
        (await _context.SatelliteApps.AsNoTracking().SingleAsync(app => app.Id == id)).SecurityStamp;

    private sealed class RecordingAppStatus : ISatelliteAppStatus
    {
        public List<Guid> Forgotten { get; } = [];

        public Task<bool> IsCurrentAsync(Guid applicationId, string? stamp, CancellationToken cancellationToken) => Task.FromResult(true);

        public void Forget(Guid applicationId) => Forgotten.Add(applicationId);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
