using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Payments.MarkPaymentRefunded;

// Only records it: the admin has sent the money back in the gateway's own panel.
public record MarkPaymentRefundedCommand(Guid PaymentId, string Note) : ICommand;
