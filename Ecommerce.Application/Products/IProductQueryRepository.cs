using Ecommerce.Application.Products.GetProductFilters;
using Ecommerce.Application.Products.SearchProduct;

namespace Ecommerce.Application.Products;

// Product reads written in SQL with Dapper. The implementation lives in Infrastructure.
public interface IProductQueryRepository
{
    Task<ProductSearchResult> SearchAsync(
        SearchProductQuery query,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    // The specification names and values of a category's products, with how many products have each value.
    Task<List<ProductFilterResponse>> GetFiltersAsync(
        Guid categoryId,
        string? market,
        CancellationToken cancellationToken = default);
}
