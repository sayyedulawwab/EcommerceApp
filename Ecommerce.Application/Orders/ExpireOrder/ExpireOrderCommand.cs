using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Orders.ExpireOrder;

// Cancels an online order nobody paid in time. Changes nothing when the order is still held for its payment.
public record ExpireOrderCommand(Guid OrderId) : ICommand;
