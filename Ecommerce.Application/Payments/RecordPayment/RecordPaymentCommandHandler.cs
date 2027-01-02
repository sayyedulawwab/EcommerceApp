using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Payments;
using Ecommerce.Application.Exceptions;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Payments.RecordPayment;

internal sealed class RecordPaymentCommandHandler(
    IApplicationDbContext dbContext,
    IPaymentGateway gateway,
    TimeProvider timeProvider,
    ILogger<RecordPaymentCommandHandler> logger)
    : ICommandHandler<RecordPaymentCommand, RecordPaymentResponse>
{
    // The return and the notice arrive together, and an admin may be at the order too.
    private const int Attempts = 3;

    public async Task<Result<RecordPaymentResponse>> HandleAsync(RecordPaymentCommand request, CancellationToken cancellationToken)
    {
        if (!gateway.IsAvailable)
        {
            return Result.Failure<RecordPaymentResponse>(PaymentErrors.NotAvailable);
        }

        Payment? payment = await FindAsync(request.Reference!, cancellationToken);

        if (payment is null)
        {
            // The reference isn't logged: it is whatever the caller sent.
            logger.LogWarning("The gateway's return or notice names a payment this shop doesn't know");

            return new RecordPaymentResponse();
        }

        Guid paidOrderId = payment.OrderId.Value;

        // Asked once: deciding again after a conflict reads the order and the payment again, not the gateway.
        Result<IReadOnlyList<GatewayTransaction>> answer = await gateway.FindAsync(payment.Reference!, cancellationToken);

        if (answer.IsFailure)
        {
            logger.LogWarning("No answer about payment {PaymentId}; only the time of the question is saved", payment.Id.Value);
        }

        for (int attempt = 1; attempt <= Attempts && payment is not null; attempt++)
        {
            OrderId orderId = payment.OrderId;
            Order order = await dbContext.Orders.FirstAsync(order => order.Id == orderId, cancellationToken);
            DateTime utcNow = timeProvider.GetUtcNow().UtcDateTime;

            payment.Asked(utcNow);

            if (answer.IsSuccess)
            {
                OrderPaymentService.Record(order, payment, answer.Value, utcNow);
            }

            try
            {
                // One save, so the order is never paid without its payment record.
                await dbContext.SaveChangesAsync(cancellationToken);

                if (answer.IsSuccess && payment.Status == PaymentStatus.NeedsAttention)
                {
                    logger.LogWarning("Payment {PaymentId} needs attention: {Reason}", payment.Id.Value, payment.AttentionReason);
                }

                return new RecordPaymentResponse { OrderId = paidOrderId, IsAnswered = answer.IsSuccess };
            }
            catch (ConcurrencyException)
            {
                // Another call got there first. Forget what was read, so that it is read as it is now.
                dbContext.Orders.Entry(order).State = EntityState.Detached;
                dbContext.Payments.Entry(payment).State = EntityState.Detached;
                payment = await FindAsync(request.Reference!, cancellationToken);
            }
        }

        logger.LogWarning("The payment of order {OrderId} kept changing; nothing is recorded", paidOrderId);

        return new RecordPaymentResponse { OrderId = paidOrderId };
    }

    private Task<Payment?> FindAsync(string reference, CancellationToken cancellationToken)
    {
        return dbContext.Payments.FirstOrDefaultAsync(payment => payment.Reference == reference, cancellationToken);
    }
}
