using VoucherCampaigns.Application.Common;

namespace VoucherCampaigns.Application.Identity;

public interface ISatelliteAppManagementService
{
    Task<CreateSatelliteAppResponse> CreateAsync(CreateSatelliteAppRequest request, CancellationToken cancellationToken);
    Task<PagedResult<SatelliteAppItemResponse>> GetByNetworkAsync(Guid networkId, int? page, int? pageSize, CancellationToken cancellationToken);
    Task<SatelliteAppItemResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<SatelliteAppItemResponse> UpdateAsync(Guid id, UpdateSatelliteAppRequest request, CancellationToken cancellationToken);
    Task<SatelliteAppItemResponse> DeactivateAsync(Guid id, CancellationToken cancellationToken);
    Task<RotateSecretResponse> RotateSecretAsync(Guid id, CancellationToken cancellationToken);
}
