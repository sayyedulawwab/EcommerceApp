namespace Ecommerce.Application.Payments.GetUnfinishedPayments;

public sealed class UnfinishedPaymentResponse
{
    public Guid Id { get; init; }
    public required string Reference { get; init; }
}
