using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Payments.GetUnfinishedPayments;

// The attempts to ask the gateway about now, oldest first, whatever became of their orders.
internal sealed class GetUnfinishedPaymentsQueryHandler(IApplicationDbContext dbContext, TimeProvider timeProvider)
    : IQueryHandler<GetUnfinishedPaymentsQuery, IReadOnlyList<UnfinishedPaymentResponse>>
{
    public async Task<Result<IReadOnlyList<UnfinishedPaymentResponse>>> HandleAsync(GetUnfinishedPaymentsQuery request, CancellationToken cancellationToken)
    {
        // Few at any time: a pending attempt ends within a day. So the domain's rule picks them here, and isn't
        // written a second time as a filter for the database.
        List<Payment> pending = await dbContext.Payments
            .AsNoTracking()
            .Where(payment => payment.Status == PaymentStatus.Pending)
            .OrderBy(payment => payment.CreatedOnUtc)
            .ThenBy(payment => payment.Id)
            .ToListAsync(cancellationToken);

        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

        return pending
            .Where(payment => payment.IsDueToBeAsked(utcNow))
            .Select(payment => new UnfinishedPaymentResponse
            {
                Id = payment.Id.Value,
                Reference = payment.Reference!,
            })
            .ToList();
    }
}
