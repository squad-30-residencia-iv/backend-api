using Microsoft.EntityFrameworkCore;
using VoucherCampaigns.Application.Common;
using VoucherCampaigns.Application.Identity;
using VoucherCampaigns.Domain.Identity;

namespace VoucherCampaigns.Infrastructure.Persistence.Repositories;

public class SatelliteAppRepository(AppDbContext context) : ISatelliteAppRepository
{
    public async Task<bool?> GetNetworkActiveAsync(Guid networkId, CancellationToken cancellationToken) =>
        await context.Networks.AsNoTracking()
            .Where(network => network.Id == networkId)
            .Select(network => (bool?)network.IsActive)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(SatelliteApp app, CancellationToken cancellationToken)
    {
        context.SatelliteApps.Add(app);
        // O índice único decide o clientId repetido (spec GH-071, QUA-01, D-1): conferir antes e gravar depois deixava
        // dois cadastros simultâneos passarem na conferência, e o segundo virava 500.
        await ConstraintSave.SaveAsync(context, SatelliteAppErrors.ClientIdTakenCode, SatelliteAppErrors.ClientIdTakenMessage, cancellationToken);
    }

    public Task<SatelliteApp?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.SatelliteApps.AsNoTracking().FirstOrDefaultAsync(app => app.Id == id, cancellationToken);

    public Task<SatelliteApp?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        context.SatelliteApps.FirstOrDefaultAsync(app => app.Id == id, cancellationToken);

    public Task<PagedResult<SatelliteApp>> ListByNetworkAsync(Guid networkId, PageRequest? paging, CancellationToken cancellationToken) =>
        context.SatelliteApps.AsNoTracking()
            .Where(app => app.NetworkId == networkId)
            .OrderBy(app => app.Name).ThenBy(app => app.Id)
            .ToPagedAsync(paging, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => context.SaveChangesAsync(cancellationToken);
}
