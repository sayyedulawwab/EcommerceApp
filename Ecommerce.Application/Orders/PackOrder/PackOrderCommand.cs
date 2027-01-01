using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Orders.PackOrder;

public record PackOrderCommand(Guid OrderId) : ICommand;
