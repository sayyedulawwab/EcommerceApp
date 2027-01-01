using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Orders.CancelOrderAsAdmin;

// Cancels anyone's order, also one that is already packed or shipped.
public record CancelOrderAsAdminCommand(Guid OrderId) : ICommand;
