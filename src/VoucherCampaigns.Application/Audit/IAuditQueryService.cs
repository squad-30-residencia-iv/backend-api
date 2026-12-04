using VoucherCampaigns.Application.Common;

namespace VoucherCampaigns.Application.Audit;

public interface IAuditQueryService
{
    Task<PagedResult<AuditEntryListItemResponse>> ListAsync(
        Guid? networkId,
        string? eventType,
        Guid? campaignId,
        DateTime? from,
        DateTime? to,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken);

    Task<AuditEntryDetailResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken);
}

public interface IAuditQueryRepository
{
    Task<PagedResult<AuditEntryListRow>> ListAsync(
        Guid networkId,
        string? eventType,
        Guid? campaignId,
        DateTime? fromUtc,
        DateTime? toUtcExclusive,
        PageRequest? paging,
        CancellationToken cancellationToken);

    Task<AuditEntryListRow?> FindByIdAsync(Guid id, CancellationToken cancellationToken);
}

public sealed record AuditEntryListRow(
    Guid Id,
    string EventType,
    string ActorType,
    Guid ActorId,
    Guid? NetworkId,
    Guid? CampaignId,
    string? CampaignName,
    string EntityType,
    Guid EntityId,
    DateTime OccurredAt,
    string? Payload,
    string? NetworkTimeZone);
