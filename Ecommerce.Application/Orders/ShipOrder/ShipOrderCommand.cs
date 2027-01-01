using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Orders.ShipOrder;

public record ShipOrderCommand(Guid OrderId) : ICommand;
