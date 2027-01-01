using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Orders.GetOrderById;

// The signed-in user's own order, or any order for an admin.
public record GetOrderByIdQuery(Guid UserId, bool IsAdmin, Guid OrderId) : IQuery<OrderResponse>;
