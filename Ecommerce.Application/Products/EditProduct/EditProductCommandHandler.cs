using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Products.EditProduct;
internal sealed class EditProductCommandHandler(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider,
    HybridCache cache,
    ILogger<EditProductCommandHandler> logger)
    : ICommandHandler<EditProductCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(EditProductCommand request, CancellationToken cancellationToken)
    {
        Product? product = await dbContext.Products.FirstOrDefaultAsync(product => product.Id == new ProductId(request.Id), cancellationToken);

        if (product is null)
        {
            return Result.Failure<Guid>(ProductErrors.NotFound);
        }

        if (!await dbContext.Categories.AnyAsync(category => category.Id == new CategoryId(request.CategoryId), cancellationToken))
        {
            return Result.Failure<Guid>(CategoryErrors.NotFound);
        }

        Result<ProductName> name = ProductName.Create(request.Name);
        Result<ProductDescription> description = ProductDescription.Create(request.Description);
        Result<ProductPrices> prices = ProductPrices.Create(request.PriceBdt, request.PriceUsd);

        if (name.IsFailure || description.IsFailure || prices.IsFailure)
        {
            return Result.Failure<Guid>(ValidationError.Collect(name, description, prices));
        }

        Result updateResult = Product.Update(
            product,
            name.Value,
            description.Value,
            prices.Value,
            request.Quantity,
            new CategoryId(request.CategoryId),
            timeProvider.GetUtcNow().UtcDateTime);

        if (updateResult.IsFailure)
        {
            return Result.Failure<Guid>(updateResult.Error);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await ProductCache.ClearAsync(cache, logger, cancellationToken);

        return product.Id.Value;
    }
}
