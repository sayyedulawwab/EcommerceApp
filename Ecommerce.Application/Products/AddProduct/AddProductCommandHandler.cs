using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Products.AddProduct;
internal sealed class AddProductCommandHandler(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider,
    HybridCache cache,
    ILogger<AddProductCommandHandler> logger)
    : ICommandHandler<AddProductCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(AddProductCommand request, CancellationToken cancellationToken)
    {
        if (!await dbContext.Categories.AnyAsync(category => category.Id == new CategoryId(request.CategoryId), cancellationToken))
        {
            return Result.Failure<Guid>(CategoryErrors.NotFound);
        }

        Result<ProductName> name = ProductName.Create(request.Name);
        Result<ProductDescription> description = ProductDescription.Create(request.Description);
        Result<ProductPrices> prices = ProductPrices.Create(request.PriceBdt, request.PriceUsd);

        List<Result<ProductSpecification>> specifications = [.. (request.Specifications ?? []).Select(item => ProductSpecification.Create(item.Name, item.Value))];

        if (name.IsFailure || description.IsFailure || prices.IsFailure || specifications.Exists(specification => specification.IsFailure))
        {
            return Result.Failure<Guid>(ValidationError.Collect([name, description, prices, .. specifications]));
        }

        Result<Product> productResult = Product.Create(
            name.Value,
            description.Value,
            prices.Value,
            [.. specifications.Select(specification => specification.Value)],
            request.Quantity,
            new CategoryId(request.CategoryId),
            timeProvider.GetUtcNow().UtcDateTime);

        if (productResult.IsFailure)
        {
            return Result.Failure<Guid>(productResult.Error);
        }

        Product product = productResult.Value;

        dbContext.Products.Add(product);

        await dbContext.SaveChangesAsync(cancellationToken);

        await ProductCache.ClearAsync(cache, logger, cancellationToken);

        return product.Id.Value;

    }
}
