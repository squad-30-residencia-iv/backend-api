using VoucherCampaigns.Application.Common;
using VoucherCampaigns.Domain.Customers;

namespace VoucherCampaigns.Application.Customers;

public interface ICustomerGroupRepository
{
    Task<PagedResult<CustomerGroup>> ListAsync(Guid networkId, bool? activeOnly, PageRequest? paging, CancellationToken cancellationToken);

    Task<CustomerGroup?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<CustomerGroup?> FindWithMembersAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<CustomerGroup>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<bool> NameExistsAsync(Guid networkId, string name, Guid? exceptId, CancellationToken cancellationToken);

    Task AddAsync(CustomerGroup group, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task<(int Total, IReadOnlyList<string> Documents)> MembersPageAsync(Guid groupId, int skip, int take, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, int>> CountMembersAsync(IReadOnlyCollection<Guid> groupIds, CancellationToken cancellationToken);

    Task<int> CountDistinctDocumentsAsync(IReadOnlyCollection<Guid> groupIds, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, int>> CountDistinctByCampaignAsync(IReadOnlyCollection<Guid> campaignIds, CancellationToken cancellationToken);

    /// <summary>União distinta dos CPFs dos grupos ativos vinculados à campanha, em ordem (spec GH-079).</summary>
    Task<IReadOnlyList<string>> ListActiveMemberDocumentsAsync(Guid campaignId, CancellationToken cancellationToken);
}
