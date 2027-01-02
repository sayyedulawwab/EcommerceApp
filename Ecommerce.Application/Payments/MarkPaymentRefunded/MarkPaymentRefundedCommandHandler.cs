using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Payments.MarkPaymentRefunded;

internal sealed class MarkPaymentRefundedCommandHandler(IApplicationDbContext dbContext, TimeProvider timeProvider)
    : ICommandHandler<MarkPaymentRefundedCommand>
{
    public async Task<Result> HandleAsync(MarkPaymentRefundedCommand request, CancellationToken cancellationToken)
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

        Result refund = payment.MarkRefunded(note.Value, timeProvider.GetUtcNow().UtcDateTime);

        if (refund.IsFailure)
        {
            return refund;
        }

        // The payment has a concurrency token, so of two admins at the same moment only one closes it.
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
