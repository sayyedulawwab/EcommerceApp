using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Exceptions;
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

        // A request without the list empties it: PUT replaces the whole product.
        List<Result<ProductSpecification>> specifications = [.. (request.Specifications ?? []).Select(item => ProductSpecification.Create(item.Name, item.Value))];

        if (name.IsFailure || description.IsFailure || prices.IsFailure || specifications.Exists(specification => specification.IsFailure))
        {
            return Result.Failure<Guid>(ValidationError.Collect([name, description, prices, .. specifications]));
        }

        Result updateResult = Product.Update(
            product,
            name.Value,
            description.Value,
            prices.Value,
            [.. specifications.Select(specification => specification.Value)],
            request.Quantity,
            request.ExpectedQuantity,
            new CategoryId(request.CategoryId),
            timeProvider.GetUtcNow().UtcDateTime);

        if (updateResult.IsFailure)
        {
            return Result.Failure<Guid>(updateResult.Error);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            // The row changed after it was read above. An order changes the stock, but another edit may not,
            // so look before saying that the stock changed.
            int? storedQuantity = await dbContext.Products
                .Where(stored => stored.Id == product.Id)
                .Select(stored => (int?)stored.Quantity)
                .SingleOrDefaultAsync(cancellationToken);

            if (storedQuantity is null || storedQuantity == request.ExpectedQuantity)
            {
                throw;
            }

            return Result.Failure<Guid>(ProductErrors.StockChanged);
        }

        await ProductCache.ClearAsync(cache, logger, cancellationToken);

        return product.Id.Value;
    }
}
