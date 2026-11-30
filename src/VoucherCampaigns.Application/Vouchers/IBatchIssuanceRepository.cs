using VoucherCampaigns.Domain.Campaigns;

namespace VoucherCampaigns.Application.Vouchers;

/// <summary>
/// Consultas da emissão do lote (spec GH-079). A reserva, a trava da campanha e a gravação do voucher são as do
/// <see cref="IConcessionRepository"/>, no mesmo contexto da requisição.
/// </summary>
public interface IBatchIssuanceRepository
{
    /// <summary>
    /// Campanhas em lote a emitir agora: com grupos, sem <c>batch_issued_at</c>, status gravado agendada ou ativa e vigência
    /// que contém <paramref name="utcNow"/> (o minuto do fim conta inteiro, D9). Das que começaram antes para as mais novas.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetDueCampaignIdsAsync(DateTime utcNow, CancellationToken cancellationToken);

    /// <summary>Campanha com a rede, os alvos (na ordem cadastrada) e os grupos; null quando não existe. Sem rastreamento.</summary>
    Task<Campaign?> FindCampaignAsync(Guid campaignId, CancellationToken cancellationToken);

    /// <summary>União dos CPFs dos grupos vinculados à campanha, sem repetição e em ordem (spec GH-079, D-4).</summary>
    Task<IReadOnlyList<string>> GetCustomerDocumentsAsync(Guid campaignId, CancellationToken cancellationToken);

    /// <summary>Grava o fim da emissão; falso quando outra instância já gravou (comando condicional).</summary>
    Task<bool> TryMarkIssuedAsync(Guid campaignId, DateTime utcNow, CancellationToken cancellationToken);
}
