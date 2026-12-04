using System.ComponentModel.DataAnnotations;

namespace VoucherCampaigns.Application.Identity;

/// <summary>Criação de aplicação satélite pelo administrador.</summary>
public record CreateSatelliteAppRequest(
    [Required(ErrorMessage = SatelliteAppContract.NameRequired)]
    [StringLength(SatelliteAppContract.NameMaxLength, MinimumLength = 1, ErrorMessage = SatelliteAppContract.NameLength)]
    string Name,

    [Required(ErrorMessage = SatelliteAppContract.ClientIdRequired)]
    [StringLength(SatelliteAppContract.ClientIdMaxLength, MinimumLength = 1, ErrorMessage = SatelliteAppContract.ClientIdLength)]
    string ClientId,

    [Required(ErrorMessage = SatelliteAppContract.NetworkRequired)]
    Guid? NetworkId,

    [Required(ErrorMessage = SatelliteAppContract.ScopesRequired)]
    IReadOnlyList<string> Scopes);

/// <summary>Atualização dos dados da aplicação satélite.</summary>
public record UpdateSatelliteAppRequest(
    [Required(ErrorMessage = SatelliteAppContract.NameRequired)]
    [StringLength(SatelliteAppContract.NameMaxLength, MinimumLength = 1, ErrorMessage = SatelliteAppContract.NameLength)]
    string Name,

    [Required(ErrorMessage = SatelliteAppContract.ScopesRequired)]
    IReadOnlyList<string> Scopes);

/// <summary>Dados cadastrais da aplicação satélite (sem segredo).</summary>
public record SatelliteAppItemResponse(
    Guid Id,
    string Name,
    string ClientId,
    Guid NetworkId,
    IReadOnlyList<string> Scopes,
    bool IsActive,
    DateTime CreatedAt)
{
    public bool Active => IsActive;
}

/// <summary>Resposta da criação com o segredo retornado uma única vez.</summary>
public record CreateSatelliteAppResponse(
    SatelliteAppItemResponse App,
    string ClientSecret);

/// <summary>Resposta da rotação de segredo com o novo segredo retornado uma única vez.</summary>
public record RotateSecretResponse(
    string ClientSecret)
{
    public string NewSecret => ClientSecret;
}
