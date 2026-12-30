using System.Globalization;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Microsoft.Extensions.Caching.Hybrid;

namespace Ecommerce.Application.Products.GetProductFilters;

internal sealed class GetProductFiltersQueryHandler(
    IProductQueryRepository productQueryRepository,
    HybridCache cache)
    : IQueryHandler<GetProductFiltersQuery, IReadOnlyList<ProductFilterResponse>>
{
    public async Task<Result<IReadOnlyList<ProductFilterResponse>>> HandleAsync(GetProductFiltersQuery request, CancellationToken cancellationToken)
    {
        // The validator requires the category.
        Guid categoryId = request.CategoryId!.Value;

        // Tagged like the product searches, so any product change clears it. Raise the version in the key whenever
        // the cached shape changes.
        List<ProductFilterResponse> filters = await cache.GetOrCreateAsync<List<ProductFilterResponse>>(
            string.Create(CultureInfo.InvariantCulture, $"products:filters:v1:{categoryId}:{request.Market}"),
            async token => await productQueryRepository.GetFiltersAsync(categoryId, request.Market, token),
            tags: [ProductCache.Tag],
            cancellationToken: cancellationToken);

        return filters;
    }
}
