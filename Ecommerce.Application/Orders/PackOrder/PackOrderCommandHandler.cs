using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Orders.PackOrder;

internal sealed class PackOrderCommandHandler(IApplicationDbContext dbContext, TimeProvider timeProvider)
    : ICommandHandler<PackOrderCommand>
{
    public async Task<Result> HandleAsync(PackOrderCommand request, CancellationToken cancellationToken)
    {
        Order? order = await dbContext.Orders.FirstOrDefaultAsync(order => order.Id == new OrderId(request.OrderId), cancellationToken);

        if (order is null)
        {
            return Result.Failure(OrderErrors.NotFound);
        }

        Result packResult = order.Pack(timeProvider.GetUtcNow().UtcDateTime);

        if (packResult.IsFailure)
        {
            return packResult;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
