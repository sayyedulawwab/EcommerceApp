using System.Net.Http.Json;
using Ecommerce.Application.Products;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ecommerce.IntegrationTests.Payments;

// The job's second step: an online order nobody pays is cancelled. Each order takes 3 of 10 keyboards.
public sealed class ExpireOrderTests
{
    private readonly IntegrationTestFactory _factory;

    public ExpireOrderTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Round_ShouldCancelTheOrderAndGiveStockAndCouponBackOnce_WhenNobodyPaysInTime()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync(coupon: CouponData.Create());
        int stockShown = await SearchedStockAsync(payments);

        // Act
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(29));
        Order kept = await order.LoadAsync(_factory);
        int stockWhileKept = await order.StockAsync(_factory);

        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(2));
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(1));

        // Assert
        Assert.Equal(OrderStatus.Placed, kept.Status);
        Assert.Equal(7, stockWhileKept);
        Assert.Equal(7, stockShown);

        Order cancelled = await order.LoadAsync(_factory);
        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        Assert.NotNull(cancelled.CancelledOnUtc);
        Assert.Equal(10, await order.StockAsync(_factory));
        Assert.Equal(0, await PlacedOrder.CouponUsesAsync(_factory));
        // The product search is cached, so this shows that the cache was cleared.
        Assert.Equal(10, await SearchedStockAsync(payments));
    }

    [Fact]
    public async Task Round_ShouldCountFromTheLatestAttempt_WhenTheCustomerStartedToPay()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();
        payments.Clock.Advance(TimeSpan.FromMinutes(25));
        string reference = await payments.StartAttemptAsync(order);

        // Act
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(29));
        OrderStatus atMinute54 = (await order.LoadAsync(_factory)).Status;
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(2));
        OrderStatus atMinute56 = (await order.LoadAsync(_factory)).Status;

        // Assert
        Assert.Equal(OrderStatus.Placed, atMinute54);
        Assert.Equal(OrderStatus.Cancelled, atMinute56);

        // The attempt is still asked about, so money that comes after all is found.
        payments.Gateway.Query = Paid;
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(1));
        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(reference, payment.Reference);
        Assert.Equal(PaymentAttentionReason.LatePayment, payment.AttentionReason);
    }

    [Fact]
    public async Task Round_ShouldPayTheOrderAndNotCancelIt_WhenThePaymentWasNotRecordedYet()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, _) = await payments.StartPaymentAsync();
        payments.Gateway.Query = Paid;

        // Act
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(31));

        // Assert
        Order paid = await order.LoadAsync(_factory);
        Assert.Equal(OrderStatus.Placed, paid.Status);
        Assert.NotNull(paid.PaidOnUtc);
        Assert.Equal(7, await order.StockAsync(_factory));
    }

    // At this age an attempt is only asked about hourly, but not while its order waits for the answer.
    [Fact]
    public async Task Round_ShouldLeaveTheOrderForTheNextRound_WhenTheGatewayDoesNotAnswer()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, _) = await payments.StartPaymentAsync();
        payments.Gateway.Query = _ => (500, "");

        // Act
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(61));
        OrderStatus withoutAnswer = (await order.LoadAsync(_factory)).Status;
        payments.Gateway.Query = _ => (200, FakeSslCommerz.Found());
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(1));

        // Assert
        Assert.Equal(OrderStatus.Placed, withoutAnswer);
        Assert.Equal(OrderStatus.Cancelled, (await order.LoadAsync(_factory)).Status);
    }

    // Either of the two may be the one that is paid.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Round_ShouldLeaveTheOrder_WhenTheGatewayAnswersAboutOnlyOneOfTwoAttempts(int unanswered)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();
        string[] references = [await payments.StartAttemptAsync(order), await payments.StartAttemptAsync(order)];
        payments.Gateway.Query = reference => reference == references[unanswered] ? (500, "") : (200, FakeSslCommerz.Found());

        // Act
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(31));

        // Assert
        Assert.Equal(OrderStatus.Placed, (await order.LoadAsync(_factory)).Status);
        Assert.Equal(7, await order.StockAsync(_factory));
    }

    [Fact]
    public async Task Round_ShouldKeepAnOrderWithARiskyPayment_UntilAnAdminRefundsIt()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, _) = await payments.StartPaymentAsync();
        payments.Gateway.Query = Risky;

        // Act
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(1));
        await payments.RunJobAfterAsync(TimeSpan.FromDays(3));
        OrderStatus whileHeld = (await order.LoadAsync(_factory)).Status;

        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        using HttpClient admin = payments.ClientFor(Guid.CreateVersion7(), admin: true);
        HttpResponseMessage refund = await admin.PostAsJsonAsync(
            $"/api/v1/admin/payments/{payment.Id.Value}/refunded", new { note = "Sent back" }, TestContext.Current.CancellationToken);
        refund.EnsureSuccessStatusCode();
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(1));

        // Assert
        Assert.Equal(PaymentAttentionReason.RiskHold, payment.AttentionReason);
        Assert.Equal(OrderStatus.Placed, whileHeld);
        Assert.Equal(OrderStatus.Cancelled, (await order.LoadAsync(_factory)).Status);
        Assert.Equal(10, await order.StockAsync(_factory));
    }

    [Fact]
    public async Task Round_ShouldNeverCancelACashOrder()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await PlacedOrder.CreateAsync(_factory);

        // Act
        await payments.RunJobAfterAsync(TimeSpan.FromDays(3));

        // Assert
        Assert.Equal(OrderStatus.Placed, (await order.LoadAsync(_factory)).Status);
    }

    // The gateway's notice arrives while the job is about to save the cancellation.
    [Theory]
    [InlineData(false, PaymentStatus.Succeeded)]
    [InlineData(true, PaymentStatus.NeedsAttention)]
    public async Task Round_ShouldNotCancelTheOrder_WhenItIsPaidAtTheSameMoment(bool risky, PaymentStatus expected)
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        (PlacedOrder order, string reference) = await FailedAttemptAsync(payments);
        payments.Gateway.Query = risky ? Risky : Paid;
        saves.BeforeSave = () => payments.CallbackAsync("ipn", reference);

        // Act
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(31));
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(1));

        // Assert
        Assert.IsType<DbUpdateConcurrencyException>(saves.Failure);
        Order kept = await order.LoadAsync(_factory);
        Assert.Equal(OrderStatus.Placed, kept.Status);
        Assert.Equal(!risky, kept.PaidOnUtc is not null);
        Assert.Equal(expected, Assert.Single(await order.PaymentsAsync(_factory)).Status);
        Assert.Equal(7, await order.StockAsync(_factory));
        Assert.DoesNotContain(payments.Logs.Entries, entry => entry.Level == LogLevel.Error);
    }

    // The job cancels the order while the gateway's notice is about to save the payment.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Notice_ShouldRecordALatePayment_WhenTheOrderExpiresAtTheSameMoment(bool risky)
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        (PlacedOrder order, string reference) = await FailedAttemptAsync(payments);
        payments.Gateway.Query = risky ? Risky : Paid;
        payments.Clock.Advance(TimeSpan.FromMinutes(31));
        saves.BeforeSave = payments.RunJobAsync;

        // Act
        await payments.CallbackAsync("ipn", reference);

        // Assert
        Assert.IsType<DbUpdateConcurrencyException>(saves.Failure);
        Order cancelled = await order.LoadAsync(_factory);
        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        Assert.Null(cancelled.PaidOnUtc);
        Assert.Equal(PaymentAttentionReason.LatePayment, Assert.Single(await order.PaymentsAsync(_factory)).AttentionReason);
    }

    // As when two containers run during a deploy.
    [Fact]
    public async Task Round_ShouldGiveTheStockBackOnce_WhenTwoRunAtTheSameMoment()
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        PlacedOrder order = await payments.PlaceOrderAsync(coupon: CouponData.Create());
        saves.BeforeSave = payments.RunJobAsync;

        // Act
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(31));

        // Assert
        Assert.IsType<DbUpdateConcurrencyException>(saves.Failure);
        Assert.Equal(OrderStatus.Cancelled, (await order.LoadAsync(_factory)).Status);
        Assert.Equal(10, await order.StockAsync(_factory));
        Assert.Equal(0, await PlacedOrder.CouponUsesAsync(_factory));
    }

    [Fact]
    public async Task Round_ShouldCancelTheOthers_WhenOneThrows()
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        PlacedOrder one = await payments.PlaceOrderAsync();
        PlacedOrder other = await payments.PlaceOrderAsync();
        saves.BeforeSave = () => throw new InvalidOperationException("The database is away.");

        // Act
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(31));
        OrderStatus[] afterOneRound = [(await one.LoadAsync(_factory)).Status, (await other.LoadAsync(_factory)).Status];
        await payments.RunJobAfterAsync(TimeSpan.FromMinutes(1));

        // Assert
        Assert.Single(afterOneRound, OrderStatus.Cancelled);
        Assert.Single(afterOneRound, OrderStatus.Placed);
        Assert.Contains(payments.Logs.Entries, entry => entry is { Level: LogLevel.Error, Exception: InvalidOperationException });
        Assert.Equal(OrderStatus.Cancelled, (await one.LoadAsync(_factory)).Status);
        Assert.Equal(OrderStatus.Cancelled, (await other.LoadAsync(_factory)).Status);
    }

    // An attempt that isn't pending, so the job goes straight to the cancellation. It can still be paid.
    private static async Task<(PlacedOrder Order, string Reference)> FailedAttemptAsync(PaymentHost payments)
    {
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        payments.Gateway.Query = _ => (200, FakeSslCommerz.Found(FakeSslCommerz.Entry(reference, "FAILED")));
        await payments.CallbackAsync("ipn", reference);

        return (order, reference);
    }

    private static (int Status, string Body) Paid(string reference) => (200, FakeSslCommerz.Found(FakeSslCommerz.Entry(reference)));

    private static (int Status, string Body) Risky(string reference) => (200, FakeSslCommerz.Found(FakeSslCommerz.Entry(reference, risk: "1")));

    private static async Task<int> SearchedStockAsync(PaymentHost payments)
    {
        using HttpClient visitor = payments.Anonymous();
        PagedResponse<ProductResponse> products = (await visitor.GetFromJsonAsync<PagedResponse<ProductResponse>>(
            "/api/v1/products", TestContext.Current.CancellationToken))!;

        return Assert.Single(products.Items).Quantity;
    }
}
