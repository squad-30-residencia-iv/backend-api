namespace VoucherCampaigns.Application.Vouchers;

/// <summary>
/// Emissão do lote na virada da vigência (spec GH-079). A mesma operação serve o job e a aprovação
/// de uma campanha que já está efetivamente ativa.
/// </summary>
public interface IBatchIssuer
{
    /// <summary>
    /// Campanhas com grupos, status gravado agendada ou ativa, vigência já iniciada e saldo restante.
    /// O status efetivo é conferido de novo na emissão.
    /// </summary>
    Task<IReadOnlyList<Guid>> DueCampaignIdsAsync(DateTime utcNow, CancellationToken cancellationToken);

    /// <summary>Emite o que falta da campanha. Devolve quantos vouchers nasceram nesta chamada.</summary>
    Task<int> IssueCampaignAsync(Guid campaignId, DateTime utcNow, CancellationToken cancellationToken);
}
