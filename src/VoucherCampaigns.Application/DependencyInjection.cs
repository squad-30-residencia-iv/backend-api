using Microsoft.Extensions.DependencyInjection;
using VoucherCampaigns.Application.Audit;
using VoucherCampaigns.Application.Campaigns;
using VoucherCampaigns.Application.Catalog;
using VoucherCampaigns.Application.Customers;
using VoucherCampaigns.Application.Dashboard;
using VoucherCampaigns.Application.Identity;
using VoucherCampaigns.Application.Organization;
using VoucherCampaigns.Application.Reports;
using VoucherCampaigns.Application.SystemStatus;
using VoucherCampaigns.Application.Vouchers;

namespace VoucherCampaigns.Application;

/// <summary>Casos de uso da Application (spec GH-095, QUA-06): o host chama só <see cref="AddApplication"/>.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services) => services
        .AddScoped<ISystemStatusService, SystemStatusService>()
        .AddScoped<ICampaignService, CampaignService>()
        .AddScoped<ICustomerGroupService, CustomerGroupService>()
        .AddScoped<ICampaignTagService, CampaignTagService>()
        .AddScoped<ICategoryService, CategoryService>()
        .AddScoped<IProductService, ProductService>()
        .AddScoped<INetworkService, NetworkService>()
        .AddScoped<IRegionService, RegionService>()
        .AddScoped<IEstablishmentService, EstablishmentService>()
        .AddScoped<IConcessionService, ConcessionService>()
        .AddScoped<IRedemptionService, RedemptionService>()
        .AddScoped<ISatelliteCampaignService, SatelliteCampaignService>()
        .AddScoped<IPortalVoucherQueryService, PortalVoucherQueryService>()
        .AddScoped<IReportService, ReportService>()
        .AddScoped<IAuditQueryService, AuditQueryService>()
        .AddScoped<IDashboardService, DashboardService>()
        .AddScoped<IBatchIssuer, BatchIssuer>()
        .AddScoped<ISatelliteAppManagementService, SatelliteAppManagementService>();
}
