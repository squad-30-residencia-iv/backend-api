using VoucherCampaigns.Application.Audit;
using VoucherCampaigns.Application.Campaigns;
using VoucherCampaigns.Application.Customers;
using VoucherCampaigns.Domain.Audit;
using VoucherCampaigns.Domain.Campaigns;
using VoucherCampaigns.Domain.Organization;
using VoucherCampaigns.Domain.Vouchers;

namespace VoucherCampaigns.Application.Vouchers;

/// <summary>
/// Emite os vouchers do lote (spec GH-079). Cada voucher é uma transação: trava a campanha, reserva,
/// grava provisório e confirma na hora, para o saldo terminar em emitidos e o voucher em disponível.
/// </summary>
public class BatchIssuer(
    IConcessionRepository concessions,
    ICampaignRepository campaigns,
    ICustomerGroupRepository groups,
    IAuditTrail audit,
    VoucherOptions options) : IBatchIssuer
{
    /// <summary>Prefixo do <c>transactionId</c> sintético. Não é compra de PDV.</summary>
    public const string TransactionPrefix = "batch:";

    public Task<IReadOnlyList<Guid>> DueCampaignIdsAsync(DateTime utcNow, CancellationToken cancellationToken) =>
        concessions.GetDueBatchCampaignIdsAsync(utcNow, cancellationToken);

    public async Task<int> IssueCampaignAsync(Guid campaignId, DateTime utcNow, CancellationToken cancellationToken)
    {
        var preview = await campaigns.FindByIdAsync(campaignId, cancellationToken);
        var ceiling = preview?.TotalVoucherLimit ?? 0;
        var issued = 0;

        while (issued < ceiling && await TryIssueOneAsync(campaignId, utcNow, cancellationToken))
        {
            issued++;
        }

        return issued;
    }

    private async Task<bool> TryIssueOneAsync(Guid campaignId, DateTime utcNow, CancellationToken cancellationToken)
    {
        await using var transaction = await concessions.BeginTransactionAsync(cancellationToken);

        try
        {
            var stored = await concessions.LockCampaignAsync(campaignId, cancellationToken);

            if (stored is not (CampaignStatus.Scheduled or CampaignStatus.Active))
            {
                return false;
            }

            var campaign = await campaigns.FindByIdAsync(campaignId, cancellationToken);

            if (campaign is null
                || campaign.CustomerGroups.Count == 0
                || !campaign.CanIssueVouchers(utcNow)
                || campaign.PerCustomerVoucherLimit is not { } customerLimit
                || campaign.MaxUsesPerVoucher is not { } maxUses)
            {
                return false;
            }

            var item = campaign.Items.OrderBy(candidate => candidate.Id).FirstOrDefault();

            if (item is null)
            {
                return false;
            }

            var establishmentId = await concessions.FindFirstActiveEstablishmentIdAsync(campaign.NetworkId, cancellationToken);

            if (establishmentId is null)
            {
                return false;
            }

            var documents = await groups.ListActiveMemberDocumentsAsync(campaign.Id, cancellationToken);
            string? document = null;
            var sequence = 0;

            foreach (var candidate in documents)
            {
                var count = await concessions.CountCustomerVouchersInCampaignAsync(campaign.Id, candidate, cancellationToken);

                if (count < customerLimit)
                {
                    document = candidate;
                    sequence = count + 1;
                    break;
                }
            }

            if (document is null)
            {
                return false;
            }

            if (await concessions.TryReserveAsync(campaign.Id, item.Id, cancellationToken) != ReserveOutcome.Reserved)
            {
                return false;
            }

            var reservedUntil = utcNow.AddMinutes(options.ReservationMinutes);
            var transactionId = $"{TransactionPrefix}{campaign.Id:N}:{document}:{sequence}";
            var concession = new Concession
            {
                Id = Guid.CreateVersion7(new DateTimeOffset(utcNow)),
                NetworkId = campaign.NetworkId,
                SatelliteAppId = Guid.Empty,
                TransactionId = transactionId,
                CustomerDocument = document,
                EstablishmentId = establishmentId.Value,
                Channel = ChannelType.Physical,
                TotalAmount = 0,
                ItemCount = 0,
                RequestedAt = utcNow,
                Status = ConcessionStatus.Provisional,
                ReservedUntil = reservedUntil
            };
            var voucher = new Voucher
            {
                Id = Guid.CreateVersion7(new DateTimeOffset(utcNow)),
                Code = VoucherCode.Generate(),
                NetworkId = campaign.NetworkId,
                CampaignId = campaign.Id,
                CampaignItemId = item.Id,
                ConcessionId = concession.Id,
                CustomerDocument = document,
                Status = VoucherStatus.Provisional,
                IssuedAt = utcNow,
                ValidUntil = VoucherValidity.Compute(campaign, utcNow),
                ReservedUntil = reservedUntil,
                MaxUses = maxUses,
                UsesCount = 0,
                EstablishmentId = establishmentId.Value,
                Channel = ChannelType.Physical
            };
            var payload = new BatchIssuedPayload("batch", transactionId, item.Id, voucher.Code, voucher.ValidUntil);

            concessions.Add(concession);
            concessions.Add(voucher);
            concessions.Add(Event(voucher.Id, VoucherEventTypes.Issued, utcNow, payload));
            audit.Append(new AuditEntry
            {
                Id = AuditIds.Next(utcNow),
                EventType = AuditEventTypes.VoucherIssued,
                ActorType = AuditActorType.Application,
                ActorId = Guid.Empty,
                NetworkId = campaign.NetworkId,
                CampaignId = campaign.Id,
                EntityType = nameof(Voucher),
                EntityId = voucher.Id,
                OccurredAt = utcNow,
                Payload = AuditJson.Serialize(payload)
            });

            if (!await concessions.TrySaveChangesAsync(cancellationToken))
            {
                return false;
            }

            // O provisório sai do rastreador antes da confirmação: o SaveChanges seguinte não o devolve a provisório.
            concessions.DetachTracked();

            if (!await concessions.TryConfirmVoucherAsync(voucher.Id, utcNow, cancellationToken))
            {
                return false;
            }

            await concessions.ConsumeReservationAsync(campaign.Id, item.Id, cancellationToken);
            await concessions.MarkConcessionAsync(concession.Id, ConcessionStatus.Confirmed, utcNow, cancellationToken);
            concessions.Add(Event(voucher.Id, VoucherEventTypes.Confirmed, utcNow, new { source = "batch" }));
            await concessions.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return true;
        }
        finally
        {
            concessions.DetachTracked();
        }
    }

    private static VoucherEvent Event(Guid voucherId, string eventType, DateTime utcNow, object? payload) => new()
    {
        Id = AuditIds.Next(utcNow),
        VoucherId = voucherId,
        EventType = eventType,
        OccurredAt = utcNow,
        Payload = payload is null ? null : AuditJson.Serialize(payload)
    };

    private sealed record BatchIssuedPayload(
        string Source, string TransactionId, Guid CampaignItemId, string Code, DateTime ValidUntil);
}
