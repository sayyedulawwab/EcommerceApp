using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Products;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Orders.CancelOrderAsAdmin;

internal sealed class CancelOrderAsAdminCommandHandler(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider,
    HybridCache cache,
    ILogger<CancelOrderAsAdminCommandHandler> logger)
    : ICommandHandler<CancelOrderAsAdminCommand>
{
    public async Task<Result> HandleAsync(CancelOrderAsAdminCommand request, CancellationToken cancellationToken)
    {
        Order? order = await dbContext.Orders
            .Include(order => order.OrderItems)
            .FirstOrDefaultAsync(order => order.Id == new OrderId(request.OrderId), cancellationToken);

        if (order is null)
        {
            return Result.Failure(OrderErrors.NotFound);
        }

        (Dictionary<ProductId, Product> products, Coupon? coupon) = await CancellationData.LoadAsync(dbContext, order, cancellationToken);

        Result cancelResult = OrderCancellationService.CancelAsAdmin(order, products, coupon, timeProvider.GetUtcNow().UtcDateTime);

        if (cancelResult.IsFailure)
        {
            return cancelResult;
        }

        // The order has a concurrency token, so of this and another change to the order made at the same time
        // only one is saved, and stock is given back once.
        await dbContext.SaveChangesAsync(cancellationToken);

        // The product search is cached, and cancelling changed the stock it shows.
        await ProductCache.ClearAsync(cache, logger, cancellationToken);

        return Result.Success();
    }
}
