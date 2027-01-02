using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Payments.AcceptPayment;

internal sealed class AcceptPaymentCommandHandler(IApplicationDbContext dbContext, TimeProvider timeProvider)
    : ICommandHandler<AcceptPaymentCommand>
{
    public async Task<Result> HandleAsync(AcceptPaymentCommand request, CancellationToken cancellationToken)
    {
        Payment? payment = await dbContext.Payments.FirstOrDefaultAsync(payment => payment.Id == new PaymentId(request.PaymentId), cancellationToken);

        if (payment is null)
        {
            return Result.Failure(PaymentErrors.NotFound);
        }

        Result<PaymentNote> note = PaymentNote.Create(request.Note);

        if (note.IsFailure)
        {
            return note;
        }

        Order order = await dbContext.Orders.FirstAsync(order => order.Id == payment.OrderId, cancellationToken);

        Result acceptance = OrderPaymentService.Accept(order, payment, note.Value, timeProvider.GetUtcNow().UtcDateTime);

        if (acceptance.IsFailure)
        {
            return acceptance;
        }

        // One save, so the order is never paid without its payment record. Both have a concurrency token: another
        // payment of the order, or its cancellation, at the same moment makes this one fail.
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
