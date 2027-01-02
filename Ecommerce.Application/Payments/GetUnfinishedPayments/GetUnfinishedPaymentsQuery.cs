using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Payments.GetUnfinishedPayments;

public record GetUnfinishedPaymentsQuery() : IQuery<IReadOnlyList<UnfinishedPaymentResponse>>;
