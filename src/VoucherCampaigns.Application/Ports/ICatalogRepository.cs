using VoucherCampaigns.Application.Common;
using VoucherCampaigns.Domain.Catalog;

namespace VoucherCampaigns.Application.Ports;

public interface ICatalogRepository
{
    Task<PagedResult<Category>> GetAllCategoriesAsync(bool? activeOnly, PageRequest? paging, CancellationToken cancellationToken);

    Task<Category?> GetCategoryByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Category> CreateCategoryAsync(Category category, CancellationToken cancellationToken);

    Task<Category> UpdateCategoryAsync(Category category, CancellationToken cancellationToken);

    Task<bool> ExistsCategoryByNameAsync(string name, Guid? excludeId, CancellationToken cancellationToken);

    Task<PagedResult<Product>> GetProductsAsync(Guid? categoryId, bool? activeOnly, PageRequest? paging, CancellationToken cancellationToken);

    Task<Product?> GetProductByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Produtos pelos ids, ativos ou não, numa consulta só (spec GH-068, D-3); ids desconhecidos ficam de fora.</summary>
    Task<IReadOnlyList<Product>> GetProductsByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Categorias pelos ids, ativas ou não, numa consulta só (spec GH-068, D-3); ids desconhecidos ficam de fora.</summary>
    Task<IReadOnlyList<Category>> GetCategoriesByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Produtos pelos códigos (sem diferenciar maiúsculas), ativos ou não; códigos desconhecidos ficam de fora.</summary>
    Task<IReadOnlyList<Product>> GetProductsByCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);

    Task<Product> CreateProductAsync(Product product, CancellationToken cancellationToken);

    Task<Product> UpdateProductAsync(Product product, CancellationToken cancellationToken);

    Task<bool> ExistsProductByCodeAsync(string code, Guid? excludeId, CancellationToken cancellationToken);
}
