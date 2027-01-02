using System.Net;
using Ecommerce.Domain.Payments;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ecommerce.IntegrationTests.Payments;

// Each test runs the job's rounds itself: the test host has no timer that does.
public sealed class UnfinishedPaymentsJobTests
{
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    private readonly IntegrationTestFactory _factory;

    public UnfinishedPaymentsJobTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Round_ShouldPayTheOrder_WhenTheCustomerPaidAndClosedTheTab()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        payments.Gateway.Query = Paid;

        // Act
        await payments.RunJobAfterAsync(OneMinute);

        // Assert
        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(reference, payment.Reference);
        Assert.NotNull((await order.LoadAsync(_factory)).PaidOnUtc);
    }

    [Fact]
    public async Task Round_ShouldRecordALatePayment_WhenTheOrderIsCancelled()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, _) = await payments.StartPaymentAsync();
        using HttpClient customer = payments.ClientFor(order.Customer.Id.Value);
        HttpResponseMessage cancel = await customer.PostAsync($"/api/v1/orders/{order.Id}/cancel", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        payments.Gateway.Query = Paid;

        // Act
        await payments.RunJobAfterAsync(OneMinute);

        // Assert
        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.NeedsAttention, payment.Status);
        Assert.Equal(PaymentAttentionReason.LatePayment, payment.AttentionReason);
    }

    [Fact]
    public async Task Round_ShouldAskEachMinuteInTheFirstHour_ThenHourly()
    {
        // Arrange
        // A long window, so the order doesn't expire: its attempts are then asked about whenever they are pending.
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, settings: ("Payments:WindowMinutes", "1440"));
        await payments.StartPaymentAsync();

        // Act
        await payments.RunJobAsync();
        int atOnce = Questions(payments);

        await payments.RunJobAfterAsync(OneMinute);
        await payments.RunJobAfterAsync(OneMinute);
        int afterTwoMinutes = Questions(payments);

        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(59));
        await payments.RunJobAfterAsync(OneMinute);
        int afterAnHour = Questions(payments);

        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(59));
        int anHourLater = Questions(payments);

        // Assert
        Assert.Equal(0, atOnce);
        Assert.Equal(2, afterTwoMinutes);
        // At 61 minutes it was 59 since the last question, so the next one came at 62, and none within the hour after.
        Assert.Equal(3, afterAnHour);
        Assert.Equal(3, anHourLater);
    }

    [Fact]
    public async Task Round_ShouldFailAnAttemptThatIsADayOld_OnlyOnceTheGatewayAnswers()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        payments.Gateway.Query = _ => (500, "");

        // Act
        await payments.RunJobAfterAsync(TimeSpan.FromHours(24));
        Payment unanswered = Assert.Single(await order.PaymentsAsync(_factory));
        payments.Gateway.Query = _ => (200, FakeSslCommerz.Found(FakeSslCommerz.Entry(reference, "PENDING")));
        await payments.RunJobAfterAsync(TimeSpan.FromHours(1));

        // Assert
        Assert.Equal(PaymentStatus.Pending, unanswered.Status);
        Assert.NotNull(unanswered.LastAskedOnUtc);
        Assert.Equal(PaymentStatus.Failed, Assert.Single(await order.PaymentsAsync(_factory)).Status);
    }

    [Fact]
    public async Task Round_ShouldAskAboutTheOthers_WhenTheGatewayDoesNotAnswerAboutOne()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder first, string firstReference) = await payments.StartPaymentAsync();
        (PlacedOrder second, _) = await payments.StartPaymentAsync();
        payments.Gateway.Query = reference => reference == firstReference ? (500, "") : Paid(reference);

        // Act
        await payments.RunJobAfterAsync(OneMinute);

        // Assert
        Payment unanswered = Assert.Single(await first.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.Pending, unanswered.Status);
        Assert.Null(unanswered.UpdatedOnUtc);
        Assert.Null((await first.LoadAsync(_factory)).PaidOnUtc);
        Assert.Equal(PaymentStatus.Succeeded, Assert.Single(await second.PaymentsAsync(_factory)).Status);
    }

    // An exception that left the job would stop the whole app.
    [Fact]
    public async Task Round_ShouldFinishTheOthers_WhenOneThrows()
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        (PlacedOrder first, _) = await payments.StartPaymentAsync();
        (PlacedOrder second, _) = await payments.StartPaymentAsync();
        payments.Gateway.Query = Paid;
        saves.BeforeSave = () => throw new InvalidOperationException("The database is away.");

        // Act
        await payments.RunJobAfterAsync(OneMinute);

        // Assert
        Assert.Equal(PaymentStatus.Pending, Assert.Single(await first.PaymentsAsync(_factory)).Status);
        Assert.Equal(PaymentStatus.Succeeded, Assert.Single(await second.PaymentsAsync(_factory)).Status);
        Assert.Contains(payments.Logs.Entries, entry => entry is { Level: LogLevel.Error, Exception: InvalidOperationException });

        // The next round finishes the first one too.
        await payments.RunJobAfterAsync(OneMinute);
        Assert.Equal(PaymentStatus.Succeeded, Assert.Single(await first.PaymentsAsync(_factory)).Status);
    }

    [Fact]
    public async Task Round_ShouldEndQuietly_WhenTheDatabaseIsAway()
    {
        // Arrange
        var reads = new RacingReads { Table = "payments" };
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, reads);
        (PlacedOrder order, _) = await payments.StartPaymentAsync();
        payments.Gateway.Query = Paid;
        reads.BeforeRead = () => throw new InvalidOperationException("The database is away.");

        // Act
        await payments.RunJobAfterAsync(OneMinute);

        // Assert
        Assert.Equal(PaymentStatus.Pending, Assert.Single(await order.PaymentsAsync(_factory)).Status);
        Assert.Contains(payments.Logs.Entries, entry => entry is { Level: LogLevel.Error, Exception: InvalidOperationException });

        // The next round finds it again.
        await payments.RunJobAfterAsync(OneMinute);
        Assert.Equal(PaymentStatus.Succeeded, Assert.Single(await order.PaymentsAsync(_factory)).Status);
    }

    // As when two containers run during a deploy.
    [Fact]
    public async Task Round_ShouldRecordThePaymentOnce_WhenTwoRunAtTheSameMoment()
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        (PlacedOrder order, _) = await payments.StartPaymentAsync();
        payments.Gateway.Query = Paid;
        saves.BeforeSave = payments.RunJobAsync;

        // Act
        await payments.RunJobAfterAsync(OneMinute);

        // Assert
        Assert.IsType<DbUpdateConcurrencyException>(saves.Failure);
        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(payment.UpdatedOnUtc, (await order.LoadAsync(_factory)).PaidOnUtc);
        Assert.DoesNotContain(payments.Logs.Entries, entry => entry.Level == LogLevel.Error);
    }

    private static (int Status, string Body) Paid(string reference) => (200, FakeSslCommerz.Found(FakeSslCommerz.Entry(reference)));

    private static int Questions(PaymentHost payments) => payments.Gateway.Requests.Count(request => request.Method == "GET");
}
