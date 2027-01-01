using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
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

        Result<Payment?> delivery = OrderDeliveryService.Deliver(order, timeProvider.GetUtcNow().UtcDateTime);

        if (delivery.IsFailure)
        {
            return delivery;
        }

        if (delivery.Value is { } payment)
        {
            dbContext.Payments.Add(payment);
        }

        // One save, so the order is never delivered or paid without its payment record.
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
