using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Orders.DeliverOrder;

public record DeliverOrderCommand(Guid OrderId) : ICommand;
