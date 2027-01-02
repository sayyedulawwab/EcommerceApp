using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Payments;
using Ecommerce.Application.Products;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Application.Orders.ExpireOrder;

internal sealed class ExpireOrderCommandHandler(
    IApplicationDbContext dbContext,
    IOptions<OnlinePaymentOptions> options,
    TimeProvider timeProvider,
    HybridCache cache,
    ILogger<ExpireOrderCommandHandler> logger)
    : ICommandHandler<ExpireOrderCommand>
{
    public async Task<Result> HandleAsync(ExpireOrderCommand request, CancellationToken cancellationToken)
    {
        Order? order = await dbContext.Orders
            .Include(order => order.OrderItems)
            .FirstOrDefaultAsync(order => order.Id == new OrderId(request.OrderId), cancellationToken);

        if (order is null)
        {
            return Result.Failure(OrderErrors.NotFound);
        }

        // Read after the order: an attempt that starts, pays or is held as risky after this changes the order too,
        // so the cancellation isn't saved.
        List<Payment> payments = await dbContext.Payments
            .AsNoTracking()
            .Where(payment => payment.OrderId == order.Id)
            .ToListAsync(cancellationToken);

        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

        // The caller found the order a moment ago, and it may have been paid since.
        if (!OrderCancellationService.IsHoldOver(order, payments, TimeSpan.FromMinutes(options.Value.WindowMinutes), utcNow))
        {
            return Result.Success();
        }

        (Dictionary<ProductId, Product> products, Coupon? coupon) = await CancellationData.LoadAsync(dbContext, order, cancellationToken);

        Result cancelResult = OrderCancellationService.Cancel(order, products, coupon, utcNow);

        if (cancelResult.IsFailure)
        {
            return cancelResult;
        }

        // The concurrency tokens let one of two cancellations at the same moment through, so the stock comes back once.
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Order {OrderId} was not paid in time and is cancelled", request.OrderId);

        // The product search is cached, and cancelling changed the stock it shows.
        await ProductCache.ClearAsync(cache, logger, cancellationToken);

        return Result.Success();
    }
}
