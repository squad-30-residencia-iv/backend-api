using VoucherCampaigns.Application.Eligibility;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Application.Common;
using VoucherCampaigns.Application.Vouchers;
using VoucherCampaigns.Domain.Campaigns;
using VoucherCampaigns.Domain.Organization;

namespace VoucherCampaigns.Application.Campaigns;

/// <summary>Campanha vigente como a aplicação satélite a vê (US-07.1, spec GH-049 D-14). Datas no fuso da rede; sem saldo.</summary>
/// <param name="Audience"><c>All</c> ou <c>Restricted</c> (spec GH-047, D-15).</param>
/// <param name="RequiredAttributes">Atributos do cliente que o satélite deve mandar na concessão desta campanha; vazio no público "todos".</param>
/// <param name="HistoryWindows">Janelas, em dias, do histórico pedido pelos critérios. Sem limites nem CPFs: só o que mandar.</param>
/// <param name="RedemptionTargets">Onde o voucher pode ser usado (spec GH-070, D-4); vazio = no alvo da concessão.</param>
/// <param name="RedemptionWindows">Dias e horários do resgate no fuso da rede (spec GH-070, D-4); vazio = sempre.</param>
/// <param name="Batch">
/// Campanha em lote (spec GH-079): os vouchers são emitidos no início da vigência para os grupos de clientes e a compra
/// não concede. O PDV só resgata; por isso a campanha não pede atributos nem histórico.
/// </param>
public record SatelliteCampaignResponse(
    Guid Id,
    string Name,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    IReadOnlyList<VoucherTargetResponse> Items,
    IReadOnlyList<SatelliteConditionResponse> Conditions,
    SatelliteScopeResponse Scope,
    string Audience,
    bool AllowUseInSamePurchase,
    decimal? MinPurchaseAmount,
    decimal? MaxPurchaseAmount,
    int? MaxUsesPerVoucher,
    IReadOnlyList<string> RequiredAttributes,
    IReadOnlyList<int> HistoryWindows,
    IReadOnlyList<RedemptionTargetResponse> RedemptionTargets,
    IReadOnlyList<RedemptionWindowResponse> RedemptionWindows,
    bool Batch);

public record SatelliteConditionResponse(string Type, decimal? MinAmount, int? MinQuantity, Guid? CategoryId, Guid? ProductId);

/// <param name="Network">Verdadeiro quando alguma linha vale para a rede inteira.</param>
/// <param name="Entries">Regiões e lojas com os canais de cada uma (a rede inteira aparece com os dois ids nulos).</param>
public record SatelliteScopeResponse(bool Network, IReadOnlyList<SatelliteScopeEntryResponse> Entries);

public record SatelliteScopeEntryResponse(Guid? RegionId, Guid? EstablishmentId, IReadOnlyList<string> Channels);

public interface ISatelliteCampaignService
{
    /// <summary>Campanhas efetivamente ativas da rede da aplicação, filtradas por loja e canal quando informados.</summary>
    Task<IReadOnlyList<SatelliteCampaignResponse>> GetActiveAsync(Guid? establishmentId, string? channel, CancellationToken cancellationToken);
}

public class SatelliteCampaignService(IConcessionRepository concessions, ICurrentSatelliteApp app, TimeProvider timeProvider) : ISatelliteCampaignService
{
    public async Task<IReadOnlyList<SatelliteCampaignResponse>> GetActiveAsync(
        Guid? establishmentId, string? channel, CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var channelFilter = string.IsNullOrWhiteSpace(channel) ? (ChannelType?)null : PurchaseParsing.ParseChannel(channel, "channel");
        Establishment? store = null;

        if (establishmentId is { } storeId)
        {
            store = await concessions.FindEstablishmentAsync(storeId, app.NetworkId, cancellationToken)
                ?? throw new ResourceNotFoundException(ConcessionContract.EstablishmentNotFoundForList);
        }

        // A campanha em lote continua na lista: o PDV resgata os vouchers dela (spec GH-079, lote na lista de vigentes).
        var campaigns = await concessions.GetApprovedCampaignsAsync(app.NetworkId, utcNow, includeBatch: true, cancellationToken);

        return campaigns
            .Where(campaign => campaign.EffectiveStatus(utcNow) == CampaignStatus.Active)
            .Where(campaign => InFilter(campaign, store, channelFilter))
            .OrderBy(campaign => campaign.EndsAt)
            .ThenBy(campaign => campaign.Name)
            .ThenBy(campaign => campaign.Id)
            .Select(Map)
            .ToList();
    }

    private static bool InFilter(Campaign campaign, Establishment? store, ChannelType? channel) =>
        (store, channel) switch
        {
            (null, null) => true,
            (null, { } onlyChannel) => campaign.Scopes.Any(scope => scope.ChannelType == onlyChannel),
            ({ } onlyStore, null) => campaign.IsInScope(onlyStore, ChannelType.Physical) || campaign.IsInScope(onlyStore, ChannelType.Virtual),
            ({ } someStore, { } someChannel) => campaign.IsInScope(someStore, someChannel)
        };

    private static SatelliteCampaignResponse Map(Campaign campaign)
    {
        var timeZone = VoucherMapper.TimeZoneOf(campaign);
        var entries = campaign.Scopes
            .OrderBy(scope => scope.Id)
            .GroupBy(scope => (scope.RegionId, scope.EstablishmentId))
            .Select(location => new SatelliteScopeEntryResponse(
                location.Key.RegionId,
                location.Key.EstablishmentId,
                location.Select(scope => scope.ChannelType).Distinct().Order().Select(scopeChannel => scopeChannel.ToString()).ToList()))
            .ToList();

        var isBatch = campaign.CustomerGroups.Count > 0;

        return new SatelliteCampaignResponse(
            campaign.Id,
            campaign.Name,
            NetworkTime.ToLocal(campaign.StartsAt, timeZone),
            NetworkTime.ToLocal(campaign.EndsAt, timeZone),
            campaign.Items.OrderBy(item => item.Id)
                .Select(item => new VoucherTargetResponse(item.TargetType.ToString(), item.CategoryId, item.ProductId, item.BenefitType.ToString(), item.BenefitValue))
                .ToList(),
            campaign.Conditions.OrderBy(condition => condition.Id)
                .Select(condition => new SatelliteConditionResponse(condition.Type.ToString(), condition.MinAmount, condition.MinQuantity, condition.CategoryId, condition.ProductId))
                .ToList(),
            new SatelliteScopeResponse(entries.Any(entry => entry.RegionId is null && entry.EstablishmentId is null), entries),
            campaign.AudienceType == CampaignAudienceType.Restricted ? "Restricted" : "All",
            campaign.AllowUseInSamePurchase,
            campaign.MinPurchaseAmount,
            campaign.MaxPurchaseAmount,
            campaign.MaxUsesPerVoucher,
            // O lote não passa pela avaliação do público na concessão: não há o que mandar.
            isBatch ? [] : RequiredAttributes(campaign),
            isBatch
                ? []
                : campaign.EligibilityCriteria.Where(criterion => criterion.WindowDays is not null)
                    .Select(criterion => criterion.WindowDays!.Value).Distinct().Order().ToList(),
            RedemptionRestrictionsMapper.Targets(campaign),
            RedemptionRestrictionsMapper.Windows(campaign),
            isBatch);
    }

    /// <summary>Nomes dos campos de <c>customer</c> na concessão (D-15), na ordem do contrato.</summary>
    /// <summary>Atributos que o satélite manda na concessão, pelo mapa único dos critérios (GH-075, D-2).</summary>
    private static List<string> RequiredAttributes(Campaign campaign) => EligibilityAttributes.Required(campaign.EligibilityCriteria);
}
