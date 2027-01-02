using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Payments.GetUnfinishedPayments;
using Ecommerce.Application.Payments.RecordPayment;
using Ecommerce.Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Payments;

// Asks the gateway about payments whose end this app was never told: the customer paid and closed the tab, and
// the gateway's notice didn't arrive. Two instances can run at once during a deploy. Both may ask; the
// concurrency tokens make sure that an answer is recorded once. Public, so that a test can run one round.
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
        foreach (UnfinishedPaymentResponse payment in await FindAsync(cancellationToken))
        {
            await AskAsync(payment, cancellationToken);
        }
    }

    private async Task<IReadOnlyList<UnfinishedPaymentResponse>> FindAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();

            Result<IReadOnlyList<UnfinishedPaymentResponse>> payments = await scope.ServiceProvider
                .GetRequiredService<IQueryHandler<GetUnfinishedPaymentsQuery, IReadOnlyList<UnfinishedPaymentResponse>>>()
                .HandleAsync(new GetUnfinishedPaymentsQuery(), cancellationToken);

            return payments.Value;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Could not look for unfinished payments; the next round tries again");

            return [];
        }
    }

    // A scope, and so a save, of its own for each: one that fails doesn't stop the others.
    private async Task AskAsync(UnfinishedPaymentResponse payment, CancellationToken cancellationToken)
    {
        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();

            await scope.ServiceProvider
                .GetRequiredService<ICommandHandler<RecordPaymentCommand, RecordPaymentResponse>>()
                .HandleAsync(new RecordPaymentCommand(payment.Reference), cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Could not finish payment {PaymentId}; the next round tries again", payment.Id);
        }
    }
}
