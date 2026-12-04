using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore;
using VoucherCampaigns.Application.Common;
using VoucherCampaigns.Application.Vouchers;
using VoucherCampaigns.Domain.Campaigns;
using VoucherCampaigns.Domain.Common;
using VoucherCampaigns.Domain.Organization;
using VoucherCampaigns.Domain.Vouchers;

namespace VoucherCampaigns.Infrastructure.Persistence.Repositories;

/// <summary>
/// Persistência do motor (spec GH-045, D-4). As mudanças de saldo e de status são comandos <c>UPDATE ... WHERE</c>
/// únicos, atômicos tanto no SQLite quanto no PostgreSQL; nenhuma lê o valor para depois gravar.
/// </summary>
public class ConcessionRepository(AppDbContext context) : IConcessionRepository
{
    /// <summary>Status gravados de uma campanha que pode estar em vigor (D-3 da GH-071).</summary>
    private static readonly CampaignStatus[] MaybeInForce =
        [CampaignStatus.Scheduled, CampaignStatus.Active, CampaignStatus.Paused];

    public Task<Establishment?> FindEstablishmentAsync(Guid establishmentId, Guid networkId, CancellationToken cancellationToken) =>
        context.Establishments.AsNoTracking()
            .Include(establishment => establishment.Channels)
            .FirstOrDefaultAsync(
                establishment => establishment.Id == establishmentId && establishment.Region!.NetworkId == networkId,
                cancellationToken);

    public Task<Concession?> FindByTransactionAsync(Guid networkId, string transactionId, CancellationToken cancellationToken) =>
        WithVoucher(context.Concessions.AsNoTracking())
            .FirstOrDefaultAsync(
                concession => concession.NetworkId == networkId && concession.TransactionId == transactionId, cancellationToken);

    public Task<Concession?> FindByIdAsync(Guid id, Guid networkId, CancellationToken cancellationToken) =>
        WithVoucher(context.Concessions.AsNoTracking())
            .FirstOrDefaultAsync(concession => concession.Id == id && concession.NetworkId == networkId, cancellationToken);

    public async Task<IReadOnlyList<Campaign>> GetApprovedCampaignsAsync(
        Guid networkId, DateTime utcNow, bool includeBatch, CancellationToken cancellationToken)
    {
        // O minuto do fim conta inteiro (D9): a campanha que termina às 23:59 ainda vale às 23:59:59 e sai às 00:00:00
        // (BusinessTime.HasPassed: agora >= fim + 1 minuto, ou seja, fim <= agora - 1 minuto).
        var endedBefore = utcNow.AddMinutes(-1);

        return await context.Campaigns.AsNoTracking()
            .Where(campaign => campaign.NetworkId == networkId
                && MaybeInForce.Contains(campaign.Status)
                && campaign.StartsAt <= utcNow
                && campaign.EndsAt > endedBefore
                && (includeBatch || !campaign.CustomerGroups.Any()))
            .Include(campaign => campaign.Network)
            .Include(campaign => campaign.CustomerGroups)
            .Include(campaign => campaign.Items.OrderBy(item => item.Id))
            .Include(campaign => campaign.Conditions.OrderBy(condition => condition.Id))
            .Include(campaign => campaign.EligibilityCriteria.OrderBy(criterion => criterion.Id))
            .Include(campaign => campaign.Scopes)
            .Include(campaign => campaign.RedemptionTargets.OrderBy(target => target.Id)).ThenInclude(target => target.Product)
            .Include(campaign => campaign.RedemptionWindows.OrderBy(window => window.Id))
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetDueBatchCampaignIdsAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        var endedBefore = utcNow.AddMinutes(-1);

        return await context.Campaigns.AsNoTracking()
            .Where(campaign =>
                (campaign.Status == CampaignStatus.Scheduled || campaign.Status == CampaignStatus.Active)
                && campaign.StartsAt <= utcNow
                && campaign.EndsAt > endedBefore
                && campaign.CustomerGroups.Any()
                && (campaign.TotalVoucherLimit == null
                    || campaign.IssuedVouchers + campaign.ReservedVouchers < campaign.TotalVoucherLimit))
            .OrderBy(campaign => campaign.StartsAt)
            .ThenBy(campaign => campaign.Id)
            .Select(campaign => campaign.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<Guid?> FindFirstActiveEstablishmentIdAsync(Guid networkId, CancellationToken cancellationToken) =>
        context.Establishments.AsNoTracking()
            .Where(establishment => establishment.IsActive && establishment.Region!.NetworkId == networkId)
            .OrderBy(establishment => establishment.Id)
            .Select(establishment => (Guid?)establishment.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public void DetachTracked() => context.ChangeTracker.Clear();

    public async Task<IReadOnlySet<Guid>> GetCampaignsListingCustomerAsync(
        IReadOnlyCollection<Guid> campaignIds, string customerDocument, CancellationToken cancellationToken)
    {
        if (campaignIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var listed = await context.CampaignEligibleCustomers.AsNoTracking()
            .Where(customer => customer.Document == customerDocument && campaignIds.Contains(customer.CampaignId))
            .Select(customer => customer.CampaignId)
            .ToListAsync(cancellationToken);

        return listed.ToHashSet();
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountCustomerVouchersAsync(
        Guid networkId, string customerDocument, CancellationToken cancellationToken)
    {
        var counts = await context.Vouchers.AsNoTracking()
            .Where(voucher => voucher.NetworkId == networkId
                && voucher.CustomerDocument == customerDocument
                && voucher.Status != VoucherStatus.Discarded)
            .GroupBy(voucher => voucher.CampaignId)
            .Select(group => new { CampaignId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        return counts.ToDictionary(entry => entry.CampaignId, entry => entry.Count);
    }

    public Task<int> CountCustomerVouchersInCampaignAsync(Guid campaignId, string customerDocument, CancellationToken cancellationToken) =>
        context.Vouchers.AsNoTracking()
            .CountAsync(voucher => voucher.CampaignId == campaignId
                && voucher.CustomerDocument == customerDocument
                && voucher.Status != VoucherStatus.Discarded,
                cancellationToken);

    public Task<PagedResult<Voucher>> GetCustomerVouchersAsync(
        Guid networkId, string customerDocument, VoucherStatus? status, DateTime utcNow, PageRequest? paging,
        CancellationToken cancellationToken) =>
        context.Vouchers.AsNoTracking()
            .Where(voucher => voucher.NetworkId == networkId && voucher.CustomerDocument == customerDocument)
            .Where(status is { } effective
                ? EffectiveStatusFilters.Voucher(effective, utcNow)
                : EffectiveStatusFilters.NotDiscarded(utcNow))
            .Include(voucher => voucher.Campaign!).ThenInclude(campaign => campaign.Network)
            .Include(voucher => voucher.Item)
            .Include(voucher => voucher.Concession)
            .OrderByDescending(voucher => voucher.IssuedAt)
            .ThenByDescending(voucher => voucher.Id)
            .ToPagedAsync(paging, cancellationToken);

    public async Task<IReadOnlyList<ExpiredReservation>> GetExpiredReservationsAsync(
        Guid? networkId, DateTime utcNow, CancellationToken cancellationToken) =>
        await context.Vouchers.AsNoTracking()
            .Where(voucher => voucher.Status == VoucherStatus.Provisional
                && voucher.ReservedUntil <= utcNow
                && (networkId == null || voucher.NetworkId == networkId))
            .OrderBy(voucher => voucher.ReservedUntil)
            .Select(voucher => new ExpiredReservation(voucher.Id, voucher.CampaignId, voucher.CampaignItemId, voucher.ConcessionId))
            .ToListAsync(cancellationToken);

    public async Task<IConcessionTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        new ConcessionTransaction(await context.Database.BeginTransactionAsync(cancellationToken));

    public async Task<ReserveOutcome> TryReserveAsync(Guid campaignId, Guid campaignItemId, CancellationToken cancellationToken)
    {
        // Primeiro comando da transação: a linha da campanha fica travada até o commit e a condição
        // é reavaliada com o valor já gravado por quem chegou antes (RNF02).
        // O status gravado entra na condição (GH-061, D-9): o cancelamento, a pausa ou o encerramento gravados no meio
        // da concessão travam a linha antes e a reserva não acontece.
        var campaignRows = await context.Campaigns
            .Where(campaign => campaign.Id == campaignId
                && (campaign.Status == CampaignStatus.Scheduled || campaign.Status == CampaignStatus.Active)
                && (campaign.TotalVoucherLimit == null
                    || campaign.IssuedVouchers + campaign.ReservedVouchers < campaign.TotalVoucherLimit))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(campaign => campaign.ReservedVouchers, campaign => campaign.ReservedVouchers + 1),
                cancellationToken);

        if (campaignRows == 0)
        {
            return await GetCampaignStatusAsync(campaignId, cancellationToken) is CampaignStatus.Scheduled or CampaignStatus.Active
                ? ReserveOutcome.CampaignSoldOut
                : ReserveOutcome.CampaignNotActive;
        }

        var itemRows = await context.CampaignItems
            .Where(item => item.Id == campaignItemId
                && (item.VoucherLimit == null || item.IssuedVouchers + item.ReservedVouchers < item.VoucherLimit))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(item => item.ReservedVouchers, item => item.ReservedVouchers + 1),
                cancellationToken);

        return itemRows == 0 ? ReserveOutcome.TargetSoldOut : ReserveOutcome.Reserved;
    }

    public Task<CampaignStatus?> LockCampaignAsync(Guid campaignId, CancellationToken cancellationToken) =>
        CampaignRowLock.LockAsync(context, campaignId, cancellationToken);

    private async Task<CampaignStatus?> GetCampaignStatusAsync(Guid campaignId, CancellationToken cancellationToken) =>
        await context.Campaigns.AsNoTracking()
            .Where(campaign => campaign.Id == campaignId)
            .Select(campaign => (CampaignStatus?)campaign.Status)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<LiveProvisionalVoucher>> GetLiveProvisionalAsync(
        Guid campaignId, DateTime utcNow, CancellationToken cancellationToken) =>
        await context.Vouchers.AsNoTracking()
            .Where(voucher => voucher.CampaignId == campaignId
                && voucher.Status == VoucherStatus.Provisional
                && voucher.ReservedUntil > utcNow)
            .OrderBy(voucher => voucher.Id)
            .Select(voucher => new LiveProvisionalVoucher(voucher.Id, voucher.CampaignId, voucher.CampaignItemId, voucher.ConcessionId))
            .ToListAsync(cancellationToken);

    public async Task<int> CancelAvailableVouchersAsync(Guid campaignId, DateTime utcNow, CancellationToken cancellationToken)
    {
        // Validade inclusiva até o último segundo (D9): o vencido fica de fora e segue Expired na leitura (GH-061, D-5).
        var now = BusinessTime.TruncateToSecond(utcNow);

        return await context.Vouchers
            .Where(voucher => voucher.CampaignId == campaignId
                && voucher.Status == VoucherStatus.Available
                && voucher.ValidUntil >= now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(voucher => voucher.Status, VoucherStatus.Cancelled)
                    .SetProperty(voucher => voucher.CancelledAt, utcNow),
                cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetCancelledVoucherIdsAsync(Guid campaignId, CancellationToken cancellationToken) =>
        await context.Vouchers.AsNoTracking()
            .Where(voucher => voucher.CampaignId == campaignId && voucher.Status == VoucherStatus.Cancelled)
            .OrderBy(voucher => voucher.Id)
            .Select(voucher => voucher.Id)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryConfirmVoucherAsync(Guid voucherId, DateTime utcNow, CancellationToken cancellationToken)
    {
        var rows = await context.Vouchers
            .Where(voucher => voucher.Id == voucherId
                && voucher.Status == VoucherStatus.Provisional
                && voucher.ReservedUntil > utcNow)
            .ExecuteUpdateAsync(
                setters => setters
                    // Resgatado na própria compra até o limite (GH-049, D-10) já nasce resgatado ao confirmar.
                    .SetProperty(
                        voucher => voucher.Status,
                        voucher => voucher.UsesCount >= voucher.MaxUses ? VoucherStatus.Redeemed : VoucherStatus.Available)
                    .SetProperty(voucher => voucher.ConfirmedAt, utcNow)
                    .SetProperty(voucher => voucher.ReservedUntil, (DateTime?)null),
                cancellationToken);

        return rows == 1;
    }

    public async Task<bool> TryDiscardVoucherAsync(
        Guid voucherId, DateTime utcNow, CancellationToken cancellationToken, bool cancelledByCampaign = false)
    {
        var rows = await context.Vouchers
            .Where(voucher => voucher.Id == voucherId && voucher.Status == VoucherStatus.Provisional)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(voucher => voucher.Status, VoucherStatus.Discarded)
                    .SetProperty(voucher => voucher.DiscardedAt, utcNow)
                    .SetProperty(voucher => voucher.CancelledAt, voucher => cancelledByCampaign ? utcNow : voucher.CancelledAt)
                    .SetProperty(voucher => voucher.ReservedUntil, (DateTime?)null),
                cancellationToken);

        return rows == 1;
    }

    public async Task ConsumeReservationAsync(Guid campaignId, Guid campaignItemId, CancellationToken cancellationToken)
    {
        await context.Campaigns
            .Where(campaign => campaign.Id == campaignId && campaign.ReservedVouchers > 0)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(campaign => campaign.ReservedVouchers, campaign => campaign.ReservedVouchers - 1)
                    .SetProperty(campaign => campaign.IssuedVouchers, campaign => campaign.IssuedVouchers + 1),
                cancellationToken);

        await context.CampaignItems
            .Where(item => item.Id == campaignItemId && item.ReservedVouchers > 0)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(item => item.ReservedVouchers, item => item.ReservedVouchers - 1)
                    .SetProperty(item => item.IssuedVouchers, item => item.IssuedVouchers + 1),
                cancellationToken);
    }

    public async Task ReleaseReservationAsync(Guid campaignId, Guid campaignItemId, CancellationToken cancellationToken)
    {
        await context.Campaigns
            .Where(campaign => campaign.Id == campaignId && campaign.ReservedVouchers > 0)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(campaign => campaign.ReservedVouchers, campaign => campaign.ReservedVouchers - 1),
                cancellationToken);

        await context.CampaignItems
            .Where(item => item.Id == campaignItemId && item.ReservedVouchers > 0)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(item => item.ReservedVouchers, item => item.ReservedVouchers - 1),
                cancellationToken);
    }

    public Task MarkConcessionAsync(Guid concessionId, ConcessionStatus status, DateTime decidedAt, CancellationToken cancellationToken) =>
        context.Concessions
            .Where(concession => concession.Id == concessionId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(concession => concession.Status, status)
                    .SetProperty(concession => concession.DecidedAt, decidedAt)
                    .SetProperty(concession => concession.ReservedUntil, (DateTime?)null),
                cancellationToken);

    public void Add(Concession concession) => context.Concessions.Add(concession);

    public void Add(Voucher voucher) => context.Vouchers.Add(voucher);

    public void Add(VoucherEvent voucherEvent) => context.VoucherEvents.Add(voucherEvent);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => context.SaveChangesAsync(cancellationToken);

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (ConstraintSave.IsUniqueViolation(exception))
        {
            // A tentativa perdida sai do contexto (spec GH-071, QUA-02): depois do conflito o serviço ainda pode gravar a
            // recusa, e a concessão, o voucher e a auditoria que não gravaram seriam inseridos de novo junto com ela.
            context.ChangeTracker.Clear();
            return false;
        }
    }

    private static IQueryable<Concession> WithVoucher(IQueryable<Concession> query) =>
        query
            .Include(concession => concession.Voucher!).ThenInclude(voucher => voucher.Campaign!).ThenInclude(campaign => campaign.Network)
            .Include(concession => concession.Voucher!).ThenInclude(voucher => voucher.Item);

    private sealed class ConcessionTransaction(IDbContextTransaction transaction) : IConcessionTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction.CommitAsync(cancellationToken);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
