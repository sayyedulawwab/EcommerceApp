using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Orders.DeliverOrder;

internal sealed class DeliverOrderCommandHandler(IApplicationDbContext dbContext, TimeProvider timeProvider)
    : ICommandHandler<DeliverOrderCommand>
{
    public async Task<Result> HandleAsync(DeliverOrderCommand request, CancellationToken cancellationToken)
    {
        Order? order = await dbContext.Orders.FirstOrDefaultAsync(order => order.Id == new OrderId(request.OrderId), cancellationToken);

        if (order is null)
        {
            return Result.Failure(OrderErrors.NotFound);
        }

        Result deliverResult = order.Deliver(timeProvider.GetUtcNow().UtcDateTime);

        if (deliverResult.IsFailure)
        {
            return deliverResult;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
