using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Payments;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Application.Payments.StartPayment;

internal sealed class StartPaymentCommandHandler(
    IApplicationDbContext dbContext,
    IPaymentGateway gateway,
    TimeProvider timeProvider,
    IOptions<OnlinePaymentOptions> options,
    ILogger<StartPaymentCommandHandler> logger)
    : ICommandHandler<StartPaymentCommand, PaymentRedirectResponse>
{
    public async Task<Result<PaymentRedirectResponse>> HandleAsync(StartPaymentCommand request, CancellationToken cancellationToken)
    {
        if (!gateway.IsAvailable)
        {
            return Result.Failure<PaymentRedirectResponse>(PaymentErrors.NotAvailable);
        }

        // Another customer's order is reported as not found, so the response doesn't reveal that it exists.
        Order? order = await dbContext.Orders
            .FirstOrDefaultAsync(order => order.Id == new OrderId(request.OrderId) && order.UserId == new UserId(request.UserId), cancellationToken);

        if (order is null)
        {
            return Result.Failure<PaymentRedirectResponse>(OrderErrors.NotFound);
        }

        // Counted after the order is read: an attempt started in between has changed the order, so this one isn't saved.
        int earlierAttempts = await dbContext.Payments.CountAsync(payment => payment.OrderId == order.Id, cancellationToken);

        Result<Payment> attempt = OrderPaymentService.Start(
            order, earlierAttempts, TimeSpan.FromMinutes(options.Value.WindowMinutes), timeProvider.GetUtcNow().UtcDateTime);

        if (attempt.IsFailure)
        {
            return Result.Failure<PaymentRedirectResponse>(attempt.Error);
        }

        Payment payment = attempt.Value;

        // Saved before the gateway is called, so there is never a payment at the gateway that we know nothing about.
        dbContext.Payments.Add(payment);
        await dbContext.SaveChangesAsync(cancellationToken);

        Result<Uri> page = await gateway.StartAsync(payment.Reference!, payment.Amount, cancellationToken);

        if (page.IsFailure)
        {
            payment.Fail(timeProvider.GetUtcNow().UtcDateTime);
            await dbContext.SaveChangesAsync(cancellationToken);

            logger.LogWarning("No payment page for payment {PaymentId} of order {OrderId}", payment.Id.Value, order.Id.Value);

            return Result.Failure<PaymentRedirectResponse>(page.Error);
        }

        return new PaymentRedirectResponse { RedirectUrl = page.Value };
    }
}
