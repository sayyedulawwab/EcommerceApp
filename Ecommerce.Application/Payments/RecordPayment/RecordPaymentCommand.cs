using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Payments.RecordPayment;

// The reference is all that is taken from the gateway's return and notice: anyone can send them, so nothing else
// in them counts.
public record RecordPaymentCommand(string? Reference) : ICommand<RecordPaymentResponse>;
