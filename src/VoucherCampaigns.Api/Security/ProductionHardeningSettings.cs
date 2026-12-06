namespace VoucherCampaigns.Api.Security;

/// <summary>
/// Proxies reversos confiáveis (SEC-12). Sem nenhum proxy ou rede configurado, os cabeçalhos
/// <c>X-Forwarded-*</c> não são aceitos e a API enxerga o IP direto da conexão.
/// </summary>
public sealed record ForwardedHeadersSettings
{
    /// <summary>Seção de configuração (variável de ambiente: <c>Hosting__ForwardedHeaders__...</c>).</summary>
    public const string SectionName = "Hosting:ForwardedHeaders";

    /// <summary>IPs individuais de proxies confiáveis.</summary>
    public string[] KnownProxies { get; init; } = [];

    /// <summary>Redes confiáveis em notação CIDR (ex.: <c>10.0.0.0/8</c>).</summary>
    public string[] KnownNetworks { get; init; } = [];

    /// <summary>Quantos saltos de <c>X-Forwarded-For</c> são lidos (1 a 10; padrão 1).</summary>
    public int ForwardLimit { get; init; } = 1;

    /// <summary>Verdadeiro quando há ao menos um proxy ou rede configurado.</summary>
    public bool IsEnabled => KnownProxies.Length > 0 || KnownNetworks.Length > 0;
}

/// <summary>Cabeçalhos de segurança e HSTS (F-05, SEC-12).</summary>
public sealed record SecurityHeadersSettings
{
    /// <summary>Seção de configuração (variável de ambiente: <c>Hosting__SecurityHeaders__...</c>).</summary>
    public const string SectionName = "Hosting:SecurityHeaders";

    /// <summary>Liga ou desliga os cabeçalhos de segurança da API.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>CSP da API (só JSON). Não é aplicada em Development, para não quebrar o OpenAPI.</summary>
    public string ContentSecurityPolicy { get; init; } = "default-src 'none'; frame-ancestors 'none'";

    /// <summary>Validade do HSTS em dias (1 a 730).</summary>
    public int HstsMaxAgeDays { get; init; } = 180;

    /// <summary>Inclui <c>includeSubDomains</c> no HSTS.</summary>
    public bool HstsIncludeSubDomains { get; init; }

    /// <summary>Inclui <c>preload</c> no HSTS. Só ligue sabendo o que a lista de preload implica.</summary>
    public bool HstsPreload { get; init; }
}
