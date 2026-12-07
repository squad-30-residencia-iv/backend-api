namespace VoucherCampaigns.Application.Campaigns;

/// <summary>
/// Versão da campanha que o cliente leu, vinda do <c>If-Match</c> (spec GH-097, ARQ-01). Nula sem o cabeçalho: vale só a
/// trava por requisição, como antes.
/// </summary>
public interface ICampaignVersionPrecondition
{
    /// <exception cref="Common.RequestValidationException">Cabeçalho mal formado.</exception>
    int? ExpectedVersion { get; }
}
