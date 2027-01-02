namespace Ecommerce.Application.Payments.RecordPayment;

public sealed class RecordPaymentResponse
{
    // Null when no payment has the reference.
    public Guid? OrderId { get; init; }

    // Whether the gateway answered and what it said is saved, also when it changed nothing.
    public bool IsAnswered { get; init; }
}
