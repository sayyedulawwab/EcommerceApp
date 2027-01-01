using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Orders.ShipOrder;

internal sealed class ShipOrderCommandHandler(IApplicationDbContext dbContext, TimeProvider timeProvider)
    : ICommandHandler<ShipOrderCommand>
{
    public async Task<Result> HandleAsync(ShipOrderCommand request, CancellationToken cancellationToken)
    {
        Order? order = await dbContext.Orders.FirstOrDefaultAsync(order => order.Id == new OrderId(request.OrderId), cancellationToken);

        if (order is null)
        {
            return Result.Failure(OrderErrors.NotFound);
        }

        Result shipResult = order.Ship(timeProvider.GetUtcNow().UtcDateTime);

        if (shipResult.IsFailure)
        {
            return shipResult;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
