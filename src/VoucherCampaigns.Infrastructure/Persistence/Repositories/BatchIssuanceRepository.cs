using Microsoft.EntityFrameworkCore;
using VoucherCampaigns.Application.Vouchers;
using VoucherCampaigns.Domain.Campaigns;

namespace VoucherCampaigns.Infrastructure.Persistence.Repositories;

public class BatchIssuanceRepository(AppDbContext context) : IBatchIssuanceRepository
{
    public async Task<IReadOnlyList<Guid>> GetDueCampaignIdsAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        // O minuto do fim conta inteiro (D9), como no motor do PDV: fim <= agora - 1 minuto já passou.
        var endedBefore = utcNow.AddMinutes(-1);

        return await context.Campaigns.AsNoTracking()
            .Where(campaign => campaign.BatchIssuedAt == null
                && (campaign.Status == CampaignStatus.Scheduled || campaign.Status == CampaignStatus.Active)
                && campaign.StartsAt <= utcNow
                && campaign.EndsAt > endedBefore
                && context.CampaignCustomerGroups.Any(link => link.CampaignId == campaign.Id))
            .OrderBy(campaign => campaign.StartsAt)
            .ThenBy(campaign => campaign.Id)
            .Select(campaign => campaign.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<Campaign?> FindCampaignAsync(Guid campaignId, CancellationToken cancellationToken) =>
        context.Campaigns.AsNoTracking()
            .Include(campaign => campaign.Network)
            .Include(campaign => campaign.Items.OrderBy(item => item.Id))
            .Include(campaign => campaign.CustomerGroups)
            .AsSplitQuery()
            .FirstOrDefaultAsync(campaign => campaign.Id == campaignId, cancellationToken);

    public async Task<IReadOnlyList<string>> GetCustomerDocumentsAsync(Guid campaignId, CancellationToken cancellationToken) =>
        await (
            from link in context.CampaignCustomerGroups.AsNoTracking()
            join member in context.CustomerGroupMembers.AsNoTracking() on link.GroupId equals member.GroupId
            where link.CampaignId == campaignId
            select member.Document)
        .Distinct()
        .OrderBy(document => document)
        .ToListAsync(cancellationToken);

    public async Task<bool> TryMarkIssuedAsync(Guid campaignId, DateTime utcNow, CancellationToken cancellationToken) =>
        await context.Campaigns
            .Where(campaign => campaign.Id == campaignId && campaign.BatchIssuedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(campaign => campaign.BatchIssuedAt, utcNow), cancellationToken) == 1;
}
