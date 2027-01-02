using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Payments.AcceptPayment;

// Takes a payment the gateway called risky as good, which pays its order.
public record AcceptPaymentCommand(Guid PaymentId, string Note) : ICommand;
