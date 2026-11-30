using VoucherCampaigns.Application.Audit;
using VoucherCampaigns.Domain.Audit;
using VoucherCampaigns.Domain.Campaigns;
using VoucherCampaigns.Domain.Vouchers;

namespace VoucherCampaigns.Application.Vouchers;

/// <summary>Como terminou uma passagem da emissão do lote.</summary>
public enum BatchIssueOutcome
{
    /// <summary>Todos os CPFs têm os vouchers do limite por cliente.</summary>
    Completed,

    /// <summary>O teto da campanha (ou a cota de todos os alvos) acabou no meio.</summary>
    SoldOut,

    /// <summary>A campanha não está efetivamente ativa (fora da vigência, pausada, encerrada ou cancelada): nada a emitir agora.</summary>
    NotActive,

    /// <summary>A campanha não existe ou não tem grupos.</summary>
    NotBatch,

    /// <summary>A emissão já terminou antes (<c>batch_issued_at</c> gravado).</summary>
    AlreadyIssued
}

public record BatchIssueResult(BatchIssueOutcome Outcome, int Customers, int Issued);

/// <summary>Emissão dos vouchers da campanha em lote na virada da vigência (spec GH-079).</summary>
public interface IBatchIssuer
{
    /// <summary>Emite as campanhas em lote que chegaram ao início da vigência; devolve quantos vouchers emitiu.</summary>
    Task<int> IssueDueAsync(DateTime utcNow, CancellationToken cancellationToken);

    /// <summary>Emite uma campanha em lote, se estiver efetivamente ativa. Idempotente por CPF.</summary>
    Task<BatchIssueResult> IssueAsync(Guid campaignId, DateTime utcNow, CancellationToken cancellationToken);
}

/// <summary>
/// Cada voucher numa transação (spec GH-079, D-1): trava a campanha, reconta os vouchers do CPF e só então reserva e
/// consome o saldo. Duas passagens ou duas instâncias não duplicam: a segunda vê, sob a trava, o voucher da primeira.
/// O voucher nasce disponível, sem concessão, loja nem canal (D-5).
/// </summary>
public class BatchIssuer(IBatchIssuanceRepository batches, IConcessionRepository concessions, IAuditTrail audit) : IBatchIssuer
{
    public async Task<int> IssueDueAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        var issued = 0;

        foreach (var campaignId in await batches.GetDueCampaignIdsAsync(utcNow, cancellationToken))
        {
            issued += (await IssueAsync(campaignId, utcNow, cancellationToken)).Issued;
        }

        return issued;
    }

    public async Task<BatchIssueResult> IssueAsync(Guid campaignId, DateTime utcNow, CancellationToken cancellationToken)
    {
        var campaign = await batches.FindCampaignAsync(campaignId, cancellationToken);

        if (campaign is null || !campaign.IsBatch)
        {
            return new BatchIssueResult(BatchIssueOutcome.NotBatch, 0, 0);
        }

        if (campaign.BatchIssuedAt is not null)
        {
            return new BatchIssueResult(BatchIssueOutcome.AlreadyIssued, 0, 0);
        }

        if (campaign.EffectiveStatus(utcNow) != CampaignStatus.Active)
        {
            return new BatchIssueResult(BatchIssueOutcome.NotActive, 0, 0);
        }

        var documents = await batches.GetCustomerDocumentsAsync(campaignId, cancellationToken);
        var perCustomer = campaign.PerCustomerVoucherLimit ?? 1;
        var soldOutTargets = new HashSet<Guid>();
        var issued = 0;
        var outcome = BatchIssueOutcome.Completed;

        foreach (var document in documents)
        {
            var step = IssueStep.Issued;

            while (step == IssueStep.Issued)
            {
                step = await IssueOneAsync(campaign, document, perCustomer, soldOutTargets, utcNow, cancellationToken);

                if (step is IssueStep.Issued or IssueStep.IssuedLast)
                {
                    issued++;
                }
            }

            if (step is IssueStep.SoldOut or IssueStep.NotActive)
            {
                outcome = step == IssueStep.SoldOut ? BatchIssueOutcome.SoldOut : BatchIssueOutcome.NotActive;
                break;
            }
        }

        // Pausada, encerrada ou cancelada no meio: a próxima passagem retoma de onde parou, se voltar a valer (D-2).
        if (outcome == BatchIssueOutcome.NotActive)
        {
            return new BatchIssueResult(outcome, documents.Count, issued);
        }

        // Só quem grava o fim registra o resumo: duas instâncias não duplicam a auditoria (D-7).
        if (await batches.TryMarkIssuedAsync(campaignId, utcNow, cancellationToken))
        {
            audit.Append(new AuditEntry
            {
                Id = Guid.CreateVersion7(new DateTimeOffset(utcNow)),
                EventType = AuditEventTypes.CampaignBatchIssued,
                ActorType = AuditActorType.System,
                ActorId = Guid.Empty,
                NetworkId = campaign.NetworkId,
                CampaignId = campaignId,
                EntityType = nameof(Campaign),
                EntityId = campaignId,
                OccurredAt = utcNow,
                Payload = AuditJson.Serialize(new BatchAuditPayload(documents.Count, issued, outcome == BatchIssueOutcome.SoldOut))
            });
            await concessions.SaveChangesAsync(cancellationToken);
        }

        return new BatchIssueResult(outcome, documents.Count, issued);
    }

    private enum IssueStep
    {
        /// <summary>Emitiu e o CPF ainda tem vaga no limite por cliente.</summary>
        Issued,

        /// <summary>Emitiu o último voucher do limite deste CPF.</summary>
        IssuedLast,

        /// <summary>O CPF já tinha todos os vouchers (outra passagem ou instância emitiu).</summary>
        CustomerServed,

        SoldOut,
        NotActive
    }

    /// <summary>Um voucher para o CPF, se ainda faltar: trava, reconta, reserva no primeiro alvo com cota (D-3) e grava.</summary>
    private async Task<IssueStep> IssueOneAsync(
        Campaign campaign,
        string document,
        int perCustomer,
        HashSet<Guid> soldOutTargets,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        foreach (var target in campaign.Items.OrderBy(item => item.Id).Where(item => !soldOutTargets.Contains(item.Id)))
        {
            await using var transaction = await concessions.BeginTransactionAsync(cancellationToken);

            if (await concessions.LockCampaignAsync(campaign.Id, cancellationToken) is not (CampaignStatus.Scheduled or CampaignStatus.Active))
            {
                return IssueStep.NotActive;
            }

            var owned = await concessions.CountCustomerVouchersInCampaignAsync(campaign.Id, document, cancellationToken);

            if (owned >= perCustomer)
            {
                return IssueStep.CustomerServed;
            }

            switch (await concessions.TryReserveAsync(campaign.Id, target.Id, cancellationToken))
            {
                case ReserveOutcome.CampaignSoldOut:
                    return IssueStep.SoldOut;
                case ReserveOutcome.CampaignNotActive:
                    return IssueStep.NotActive;
                case ReserveOutcome.TargetSoldOut:
                    // A reserva da campanha feita antes de a cota do alvo falhar sai com esta transação, sem commit.
                    soldOutTargets.Add(target.Id);
                    continue;
            }

            var voucher = new Voucher
            {
                Id = Guid.CreateVersion7(new DateTimeOffset(utcNow)),
                Code = VoucherCode.Generate(),
                NetworkId = campaign.NetworkId,
                CampaignId = campaign.Id,
                CampaignItemId = target.Id,
                CustomerDocument = document,
                Status = VoucherStatus.Available,
                IssuedAt = utcNow,
                ValidUntil = VoucherValidity.Compute(campaign, utcNow),
                MaxUses = campaign.MaxUsesPerVoucher
                    ?? throw new InvalidOperationException("A campanha aprovada não tem as utilizações por voucher."),
                UsesCount = 0
            };

            await concessions.ConsumeReservationAsync(campaign.Id, target.Id, cancellationToken);
            concessions.Add(voucher);
            concessions.Add(new VoucherEvent
            {
                Id = Guid.CreateVersion7(new DateTimeOffset(utcNow)),
                VoucherId = voucher.Id,
                EventType = VoucherEventTypes.Issued,
                OccurredAt = utcNow,
                Payload = AuditJson.Serialize(new BatchIssuedPayload(BatchOrigin, campaign.Id, target.Id, voucher.ValidUntil))
            });
            await concessions.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return owned + 1 >= perCustomer ? IssueStep.IssuedLast : IssueStep.Issued;
        }

        // Nenhum alvo com cota: o lote não tem mais o que emitir.
        return IssueStep.SoldOut;
    }

    private const string BatchOrigin = "CustomerGroups";

    private sealed record BatchIssuedPayload(string Origin, Guid CampaignId, Guid CampaignItemId, DateTime ValidUntil);

    private sealed record BatchAuditPayload(int Customers, int Issued, bool SoldOut);
}
