using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Users;

namespace Ecommerce.Application.Orders.GetOrderById;
internal sealed class GetOrderByIdQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetOrderByIdQuery, OrderResponse>
{
    public async Task<Result<OrderResponse>> HandleAsync(GetOrderByIdQuery request, CancellationToken cancellationToken)
    {
        IQueryable<Order> query = dbContext.Orders.Where(order => order.Id == new OrderId(request.OrderId));

        // Another customer's order is reported as not found, so the response doesn't reveal that it exists.
        if (!request.IsAdmin)
        {
            query = query.Where(order => order.UserId == new UserId(request.UserId));
        }

        List<OrderResponse> orders = await OrderResponseData.LoadAsync(dbContext, query, forAdmin: request.IsAdmin, cancellationToken);

        if (orders.Count == 0)
        {
            return Result.Failure<OrderResponse>(OrderErrors.NotFound);
        }

        return orders[0];
    }
}
