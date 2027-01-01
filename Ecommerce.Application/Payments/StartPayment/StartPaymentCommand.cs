using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Payments.StartPayment;

public record StartPaymentCommand(Guid UserId, Guid OrderId) : ICommand<PaymentRedirectResponse>;
