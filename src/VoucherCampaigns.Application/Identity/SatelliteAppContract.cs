namespace VoucherCampaigns.Application.Identity;

/// <summary>Mensagens de validação do cadastro de aplicações satélite (spec GH-095, QUA-04).</summary>
public static class SatelliteAppContract
{
    public const int NameMaxLength = 150;
    public const int ClientIdMaxLength = 100;

    public const string NameRequired = "Nome é obrigatório.";
    public const string NameLength = "Nome deve ter entre 1 e 150 caracteres.";
    public const string ClientIdRequired = "ClientId é obrigatório.";
    public const string ClientIdLength = "ClientId deve ter entre 1 e 100 caracteres.";
    public const string NetworkRequired = "A rede é obrigatória.";
    public const string ScopesRequired = "Escopos são obrigatórios.";
    public const string ScopeInvalid = "Escopo informado inválido.";
    public const string AppNotFound = "Aplicação satélite não encontrada.";
}

/// <summary>Códigos de <c>422</c> do cadastro de aplicações satélite.</summary>
public static class SatelliteAppErrors
{
    public const string ClientIdTakenCode = "SATELLITE_CLIENT_ID_TAKEN";
    public const string ClientIdTakenMessage = "Já existe uma aplicação cadastrada com este identificador.";
    public const string NetworkNotFoundCode = "SATELLITE_APP_NETWORK_NOT_FOUND";
    public const string NetworkNotFoundMessage = "Rede informada não encontrada";
    public const string NetworkInactiveCode = "SATELLITE_APP_NETWORK_INACTIVE";
    public const string NetworkInactiveMessage = "Rede informada está inativa";
}
