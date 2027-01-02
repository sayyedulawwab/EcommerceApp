using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ecommerce.Application.Payments.GetUnfinishedPayments;

// What the job has to do now: attempts to ask the gateway about, whatever became of their orders, and orders nobody
// paid in time. Both are few at any time: an attempt ends within about a day once the gateway answers, and such an
// order is cancelled, unless an admin has to look at its payment. So the domain's rules pick them here, and aren't
// written a second time as filters for the database.
internal sealed class GetUnfinishedPaymentsQueryHandler(
    IApplicationDbContext dbContext,
    IOptions<OnlinePaymentOptions> options,
    TimeProvider timeProvider)
    : IQueryHandler<GetUnfinishedPaymentsQuery, UnfinishedPaymentsResponse>
{
    public async Task<Result<UnfinishedPaymentsResponse>> HandleAsync(GetUnfinishedPaymentsQuery request, CancellationToken cancellationToken)
    {
        DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;
        HashSet<OrderId> expiredOrderIds = await FindExpiredOrdersAsync(utcNow, cancellationToken);

        List<Payment> pending = await dbContext.Payments
            .AsNoTracking()
            .Where(payment => payment.Status == PaymentStatus.Pending)
            .OrderBy(payment => payment.CreatedOnUtc)
            .ThenBy(payment => payment.Id)
            .ToListAsync(cancellationToken);

        return new UnfinishedPaymentsResponse
        {
            // Each attempt of an expired order, also one that isn't due: the order waits for the answer.
            Payments = pending
                .Where(payment => payment.IsDueToBeAsked(utcNow) || expiredOrderIds.Contains(payment.OrderId))
                .Select(payment => new UnfinishedPaymentResponse
                {
                    Id = payment.Id.Value,
                    OrderId = payment.OrderId.Value,
                    Reference = payment.Reference!,
                })
                .ToList(),
            ExpiredOrderIds = expiredOrderIds.Select(orderId => orderId.Value).ToList(),
        };
    }

    private async Task<HashSet<OrderId>> FindExpiredOrdersAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        var window = TimeSpan.FromMinutes(options.Value.WindowMinutes);
        DateTime placedBefore = utcNow - window;

        // Only leaves out orders that can't be over yet.
        List<Order> unpaid = await dbContext.Orders
            .AsNoTracking()
            .Where(order => order.PaymentMethod == PaymentMethod.Online
                && order.Status == OrderStatus.Placed
                && order.PaidOnUtc == null
                && order.CreatedOnUtc < placedBefore)
            .ToListAsync(cancellationToken);

        var unpaidIds = unpaid.Select(order => order.Id).ToList();

        List<Payment> payments = await dbContext.Payments
            .AsNoTracking()
            .Where(payment => unpaidIds.Contains(payment.OrderId))
            .ToListAsync(cancellationToken);

        ILookup<OrderId, Payment> paymentsByOrder = payments.ToLookup(payment => payment.OrderId);

        return unpaid
            .Where(order => OrderCancellationService.IsHoldOver(order, [.. paymentsByOrder[order.Id]], window, utcNow))
            .Select(order => order.Id)
            .ToHashSet();
    }
}
