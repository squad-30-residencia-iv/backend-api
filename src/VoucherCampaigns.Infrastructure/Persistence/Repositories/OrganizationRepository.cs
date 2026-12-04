using Microsoft.EntityFrameworkCore;
using VoucherCampaigns.Application.Common;
using VoucherCampaigns.Application.Ports;
using VoucherCampaigns.Domain.Organization;

namespace VoucherCampaigns.Infrastructure.Persistence.Repositories;

public class OrganizationRepository(AppDbContext context) : IOrganizationRepository, IEstablishmentImportStore
{
    async Task<IReadOnlyList<string>> IEstablishmentImportStore.GetExistingCodesAsync(
        Guid regionId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        await context.Establishments.AsNoTracking()
            .Where(establishment => establishment.RegionId == regionId && codes.Contains(establishment.Code))
            .Select(establishment => establishment.Code)
            .ToListAsync(cancellationToken);

    async Task IEstablishmentImportStore.AddAllAsync(IReadOnlyList<Establishment> establishments, CancellationToken cancellationToken)
    {
        // Uma gravação só: o índice único de (região, código) recusa o lote inteiro se outra importação gravou antes.
        context.Establishments.AddRange(establishments);
        await ConstraintSave.SaveAsync(
            context, OrganizationErrors.EstablishmentCodeTakenCode, OrganizationErrors.EstablishmentCodeTakenMessage, cancellationToken);
    }

    public Task<PagedResult<Network>> GetNetworksAsync(bool? activeOnly, PageRequest? paging, CancellationToken cancellationToken) =>
        Active(context.Networks.AsNoTracking(), activeOnly)
            .OrderBy(network => network.Name).ThenBy(network => network.Id)
            .ToPagedAsync(paging, cancellationToken);

    public Task<Network?> GetNetworkByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.Networks.AsNoTracking().FirstOrDefaultAsync(network => network.Id == id, cancellationToken);

    public async Task<Network> CreateNetworkAsync(Network network, CancellationToken cancellationToken)
    {
        context.Networks.Add(network);
        await ConstraintSave.SaveAsync(context, OrganizationErrors.NetworkNameTakenCode, OrganizationErrors.NetworkNameTakenMessage, cancellationToken);
        return network;
    }

    public async Task<Network> UpdateNetworkAsync(Network network, CancellationToken cancellationToken)
    {
        IQueryable<Network> query = context.Networks;

        if (!network.IsActive)
        {
            query = query
                .Include(stored => stored.Regions)
                .ThenInclude(region => region.Establishments);
        }

        var stored = await query.FirstAsync(stored => stored.Id == network.Id, cancellationToken);
        stored.Name = network.Name;
        stored.TimeZone = network.TimeZone;
        stored.IsActive = network.IsActive;

        // Rede, regiões e lojas na mesma gravação (US-02.2). Os canais são atributo da loja e não mudam.
        if (!network.IsActive)
        {
            foreach (var region in stored.Regions)
            {
                region.IsActive = false;

                foreach (var establishment in region.Establishments)
                {
                    establishment.IsActive = false;
                }
            }
        }

        await ConstraintSave.SaveAsync(context, OrganizationErrors.NetworkNameTakenCode, OrganizationErrors.NetworkNameTakenMessage, cancellationToken);
        return stored;
    }

    public Task<bool> ExistsNetworkByNameAsync(string name, Guid? excludeId, CancellationToken cancellationToken) =>
        context.Networks.AnyAsync(network => network.Name == name && (excludeId == null || network.Id != excludeId), cancellationToken);

    public Task<PagedResult<Region>> GetRegionsAsync(Guid networkId, bool? activeOnly, PageRequest? paging, CancellationToken cancellationToken) =>
        Active(context.Regions.AsNoTracking().Where(region => region.NetworkId == networkId), activeOnly)
            .OrderBy(region => region.Name).ThenBy(region => region.Id)
            .ToPagedAsync(paging, cancellationToken);

    public Task<Region?> GetRegionByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.Regions.AsNoTracking().FirstOrDefaultAsync(region => region.Id == id, cancellationToken);

    public async Task<Region> CreateRegionAsync(Region region, CancellationToken cancellationToken)
    {
        context.Regions.Add(region);
        await ConstraintSave.SaveAsync(context, OrganizationErrors.RegionNameTakenCode, OrganizationErrors.RegionNameTakenMessage, cancellationToken);
        return region;
    }

    public async Task<Region> UpdateRegionAsync(Region region, CancellationToken cancellationToken)
    {
        IQueryable<Region> query = context.Regions;

        if (!region.IsActive)
        {
            query = query.Include(stored => stored.Establishments);
        }

        var stored = await query.FirstAsync(stored => stored.Id == region.Id, cancellationToken);
        stored.Name = region.Name;
        stored.IsActive = region.IsActive;

        if (!region.IsActive)
        {
            foreach (var establishment in stored.Establishments)
            {
                establishment.IsActive = false;
            }
        }

        await ConstraintSave.SaveAsync(context, OrganizationErrors.RegionNameTakenCode, OrganizationErrors.RegionNameTakenMessage, cancellationToken);
        return stored;
    }

    public Task<bool> ExistsRegionByNameInNetworkAsync(Guid networkId, string name, Guid? excludeId, CancellationToken cancellationToken) =>
        context.Regions.AnyAsync(
            region => region.NetworkId == networkId && region.Name == name && (excludeId == null || region.Id != excludeId),
            cancellationToken);

    public Task<PagedResult<Establishment>> GetEstablishmentsAsync(
        Guid regionId, bool? activeOnly, PageRequest? paging, CancellationToken cancellationToken) =>
        Active(
                context.Establishments.AsNoTracking()
                    .Include(establishment => establishment.Channels)
                    .Where(establishment => establishment.RegionId == regionId),
                activeOnly)
            .OrderBy(establishment => establishment.Name).ThenBy(establishment => establishment.Id)
            .ToPagedAsync(paging, cancellationToken);

    public Task<Establishment?> GetEstablishmentByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.Establishments.AsNoTracking()
            .Include(establishment => establishment.Channels)
            .FirstOrDefaultAsync(establishment => establishment.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Region>> GetRegionsByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await context.Regions.AsNoTracking().Where(region => ids.Contains(region.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Establishment>> GetEstablishmentsByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await context.Establishments.AsNoTracking()
                .Include(establishment => establishment.Channels)
                .Include(establishment => establishment.Region)
                .Where(establishment => ids.Contains(establishment.Id))
                .AsSplitQuery()
                .ToListAsync(cancellationToken);

    public async Task<Establishment> CreateEstablishmentAsync(Establishment establishment, CancellationToken cancellationToken)
    {
        context.Establishments.Add(establishment);
        await ConstraintSave.SaveAsync(
            context, OrganizationErrors.EstablishmentCodeTakenCode, OrganizationErrors.EstablishmentCodeTakenMessage, cancellationToken);
        return establishment;
    }

    public async Task<Establishment> UpdateEstablishmentAsync(Establishment establishment, CancellationToken cancellationToken)
    {
        var stored = await context.Establishments
            .Include(stored => stored.Channels)
            .FirstAsync(stored => stored.Id == establishment.Id, cancellationToken);
        stored.Code = establishment.Code;
        stored.Name = establishment.Name;
        stored.IsActive = establishment.IsActive;

        // Loja e canais na mesma gravação: o canal que já existe é atualizado, o novo é inserido.
        foreach (var channel in establishment.Channels)
        {
            var storedChannel = stored.Channels.FirstOrDefault(candidate => candidate.Id == channel.Id);

            if (storedChannel is null)
            {
                context.Channels.Add(channel);
            }
            else
            {
                storedChannel.IsActive = channel.IsActive;
            }
        }

        await ConstraintSave.SaveAsync(
            context, OrganizationErrors.EstablishmentCodeTakenCode, OrganizationErrors.EstablishmentCodeTakenMessage, cancellationToken);
        return stored;
    }

    public Task<bool> ExistsEstablishmentByCodeInRegionAsync(Guid regionId, string code, Guid? excludeId, CancellationToken cancellationToken) =>
        context.Establishments.AnyAsync(
            establishment => establishment.RegionId == regionId && establishment.Code == code && (excludeId == null || establishment.Id != excludeId),
            cancellationToken);

    private static IQueryable<T> Active<T>(IQueryable<T> query, bool? activeOnly) where T : class =>
        activeOnly switch
        {
            true => query.Where(entity => EF.Property<bool>(entity, "IsActive")),
            false => query.Where(entity => !EF.Property<bool>(entity, "IsActive")),
            _ => query
        };
}
