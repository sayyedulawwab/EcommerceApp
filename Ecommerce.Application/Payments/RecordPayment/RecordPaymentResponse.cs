namespace Ecommerce.Application.Payments.RecordPayment;

public sealed class RecordPaymentResponse
{
    // Null when no payment has the reference.
    public Guid? OrderId { get; init; }
}
