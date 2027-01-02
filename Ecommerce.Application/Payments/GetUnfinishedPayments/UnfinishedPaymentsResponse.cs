namespace Ecommerce.Application.Payments.GetUnfinishedPayments;

public sealed class UnfinishedPaymentsResponse
{
    // The attempts to ask the gateway about, oldest first.
    public IReadOnlyList<UnfinishedPaymentResponse> Payments { get; init; } = [];

    // The orders to cancel once the gateway has answered about their attempts in Payments. They are still unpaid
    // as far as this app knows.
    public IReadOnlyList<Guid> ExpiredOrderIds { get; init; } = [];
}
