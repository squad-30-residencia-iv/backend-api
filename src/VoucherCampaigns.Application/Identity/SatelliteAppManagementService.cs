using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Application.Common;
using VoucherCampaigns.Domain.Common;
using VoucherCampaigns.Domain.Identity;

namespace VoucherCampaigns.Application.Identity;

/// <summary>
/// Cadastro de aplicações satélite pelo administrador (GH-028). Fica na Application e fala só com portas
/// (spec GH-095, QUA-04); o comportamento é o da versão que estava na Infrastructure.
/// </summary>
public class SatelliteAppManagementService(
    ISatelliteAppRepository apps,
    ISatelliteSecretGenerator secrets,
    TimeProvider timeProvider,
    ISatelliteAppStatus appStatus) : ISatelliteAppManagementService
{
    public async Task<CreateSatelliteAppResponse> CreateAsync(CreateSatelliteAppRequest request, CancellationToken cancellationToken)
    {
        var name = Name(request.Name);
        var clientId = InputValues.RequiredText(
            request.ClientId, nameof(request.ClientId), SatelliteAppContract.ClientIdRequired,
            SatelliteAppContract.ClientIdMaxLength, SatelliteAppContract.ClientIdLength).ToLowerInvariant();
        var networkId = InputValues.RequiredId(request.NetworkId, nameof(request.NetworkId), SatelliteAppContract.NetworkRequired);
        var scopes = Scopes(request.Scopes);

        // A rede da aplicação precisa existir e estar ativa (spec GH-071, QUA-01), no padrão do cadastro de região.
        switch (await apps.GetNetworkActiveAsync(networkId, cancellationToken))
        {
            case null:
                throw new BusinessRuleException(SatelliteAppErrors.NetworkNotFoundCode, SatelliteAppErrors.NetworkNotFoundMessage);
            case false:
                throw new BusinessRuleException(SatelliteAppErrors.NetworkInactiveCode, SatelliteAppErrors.NetworkInactiveMessage);
        }

        var (secret, hash) = secrets.Generate();

        var app = new SatelliteApp
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            ClientId = clientId,
            NetworkId = networkId,
            Scopes = scopes,
            SecretHash = hash,
            IsActive = true,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        };

        await apps.AddAsync(app, cancellationToken);

        return new CreateSatelliteAppResponse(ToResponse(app), secret);
    }

    public async Task<PagedResult<SatelliteAppItemResponse>> GetByNetworkAsync(
        Guid networkId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Parse(page, pageSize);
        var scoped = InputValues.RequiredId(networkId, nameof(networkId), SatelliteAppContract.NetworkRequired);
        var list = await apps.ListByNetworkAsync(scoped, paging, cancellationToken);

        return list.Map(ToResponse);
    }

    public async Task<SatelliteAppItemResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var app = await apps.FindAsync(id, cancellationToken)
            ?? throw new ResourceNotFoundException(SatelliteAppContract.AppNotFound);

        return ToResponse(app);
    }

    public async Task<SatelliteAppItemResponse> UpdateAsync(Guid id, UpdateSatelliteAppRequest request, CancellationToken cancellationToken)
    {
        var name = Name(request.Name);
        var scopes = Scopes(request.Scopes);
        var app = await RequireForUpdateAsync(id, cancellationToken);

        app.Name = name;

        // Escopos mudaram: o token emitido com os antigos deixa de valer (spec GH-071, D-1).
        if (!string.Equals(app.Scopes, scopes, StringComparison.Ordinal))
        {
            app.Scopes = scopes;
            app.RotateStamp();
        }

        await SaveAndForgetAsync(app, cancellationToken);

        return ToResponse(app);
    }

    public async Task<SatelliteAppItemResponse> DeactivateAsync(Guid id, CancellationToken cancellationToken)
    {
        var app = await RequireForUpdateAsync(id, cancellationToken);

        app.IsActive = false;
        app.RotateStamp();
        await SaveAndForgetAsync(app, cancellationToken);

        return ToResponse(app);
    }

    public async Task<RotateSecretResponse> RotateSecretAsync(Guid id, CancellationToken cancellationToken)
    {
        var app = await RequireForUpdateAsync(id, cancellationToken);
        var (secret, hash) = secrets.Generate();

        app.SecretHash = hash;
        app.RotateStamp();
        await SaveAndForgetAsync(app, cancellationToken);

        return new RotateSecretResponse(secret);
    }

    private static string Name(string? value) =>
        InputValues.RequiredText(
            value, nameof(CreateSatelliteAppRequest.Name), SatelliteAppContract.NameRequired,
            SatelliteAppContract.NameMaxLength, SatelliteAppContract.NameLength);

    private static string Scopes(IReadOnlyList<string>? values)
    {
        if (values is null || !SatelliteScopes.TryNormalizeAll(values, out var normalized))
        {
            throw new RequestValidationException(nameof(CreateSatelliteAppRequest.Scopes), SatelliteAppContract.ScopeInvalid);
        }

        return string.Join(' ', normalized);
    }

    private async Task<SatelliteApp> RequireForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        await apps.FindForUpdateAsync(id, cancellationToken)
            ?? throw new ResourceNotFoundException(SatelliteAppContract.AppNotFound);

    /// <summary>Grava e tira a aplicação do cache do carimbo, para a mudança valer na hora nesta instância.</summary>
    private async Task SaveAndForgetAsync(SatelliteApp app, CancellationToken cancellationToken)
    {
        await apps.SaveChangesAsync(cancellationToken);
        appStatus.Forget(app.Id);
    }

    private static SatelliteAppItemResponse ToResponse(SatelliteApp app) =>
        new(
            app.Id,
            app.Name,
            app.ClientId,
            app.NetworkId,
            app.Scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            app.IsActive,
            DateTime.SpecifyKind(app.CreatedAt, DateTimeKind.Utc));
}
