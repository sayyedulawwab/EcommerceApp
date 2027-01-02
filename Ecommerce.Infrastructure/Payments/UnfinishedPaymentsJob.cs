using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Exceptions;
using Ecommerce.Application.Orders.ExpireOrder;
using Ecommerce.Application.Payments.GetUnfinishedPayments;
using Ecommerce.Application.Payments.RecordPayment;
using Ecommerce.Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Payments;

// Asks the gateway about payments whose end this app was never told: the customer paid and closed the tab, and
// the gateway's notice didn't arrive. Then cancels the online orders nobody paid in time, which gives their stock
// back. Two instances can run at once during a deploy. Both may ask and cancel; the concurrency tokens make sure
// that it counts once. Public, so that a test can run one round.
public sealed class UnfinishedPaymentsJob(
    IServiceScopeFactory scopeFactory,
    IOptions<SslCommerzOptions> options,
    ILogger<UnfinishedPaymentsJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Without a store there is nobody to ask.
        if (!options.Value.IsConfigured)
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunRoundAsync(stoppingToken);
        }
    }

    // Nothing that goes wrong leaves this method, except the app stopping: an exception that ends a background
    // service stops the whole app.
    public async Task RunRoundAsync(CancellationToken cancellationToken)
    {
        UnfinishedPaymentsResponse unfinished = await FindAsync(cancellationToken);
        var ordersWithoutAnswer = new HashSet<Guid>();

        foreach (UnfinishedPaymentResponse payment in unfinished.Payments)
        {
            if (!await AskAsync(payment, cancellationToken))
            {
                ordersWithoutAnswer.Add(payment.OrderId);
            }
        }

        // An order that may be paid, for all we know, is left for the next round.
        foreach (Guid orderId in unfinished.ExpiredOrderIds.Where(orderId => !ordersWithoutAnswer.Contains(orderId)))
        {
            await ExpireAsync(orderId, cancellationToken);
        }
    }

    private async Task<UnfinishedPaymentsResponse> FindAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();

            Result<UnfinishedPaymentsResponse> unfinished = await scope.ServiceProvider
                .GetRequiredService<IQueryHandler<GetUnfinishedPaymentsQuery, UnfinishedPaymentsResponse>>()
                .HandleAsync(new GetUnfinishedPaymentsQuery(), cancellationToken);

            return unfinished.Value;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Could not look for unfinished payments; the next round tries again");

            return new UnfinishedPaymentsResponse();
        }
    }

    // Returns whether the gateway answered and the answer is saved. A scope, and so a save, of its own for each
    // payment and order: one that fails doesn't stop the others.
    private async Task<bool> AskAsync(UnfinishedPaymentResponse payment, CancellationToken cancellationToken)
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();

            Result<RecordPaymentResponse> recorded = await scope.ServiceProvider
                .GetRequiredService<ICommandHandler<RecordPaymentCommand, RecordPaymentResponse>>()
                .HandleAsync(new RecordPaymentCommand(payment.Reference), cancellationToken);

            return recorded.IsSuccess && recorded.Value.IsAnswered;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Could not finish payment {PaymentId}; the next round tries again", payment.Id);

            return false;
        }
    }

    private async Task ExpireAsync(Guid orderId, CancellationToken cancellationToken)
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();

            Result expired = await scope.ServiceProvider
                .GetRequiredService<ICommandHandler<ExpireOrderCommand>>()
                .HandleAsync(new ExpireOrderCommand(orderId), cancellationToken);

            if (expired.IsFailure)
            {
                logger.LogWarning("Could not cancel unpaid order {OrderId}: {Error}", orderId, expired.Error.Name);
            }
        }
        catch (ConcurrencyException exception)
        {
            // The order was paid or cancelled, or one of its products changed, at the same moment.
            logger.LogInformation(exception, "Unpaid order {OrderId} changed meanwhile; the next round looks at it again", orderId);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Could not cancel unpaid order {OrderId}; the next round tries again", orderId);
        }
    }
}
