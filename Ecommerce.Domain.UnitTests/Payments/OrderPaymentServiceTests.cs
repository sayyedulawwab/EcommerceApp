using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.UnitTests.Orders;
using Ecommerce.Domain.Users;

namespace Ecommerce.Domain.UnitTests.Payments;

// The order's total is 100 BDT.
public class OrderPaymentServiceTests
{
    private static readonly DateTime PlacedOnUtc = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime UtcNow = PlacedOnUtc.AddMinutes(5);

    [Fact]
    public void Record_Should_PayTheOrder_WhenTheAmountMatches()
    {
        (Order order, Payment payment) = Attempt();

        OrderPaymentService.Record(order, payment, [Paid("BANK1")], UtcNow);

        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal("BANK1", payment.GatewayId);
        Assert.Equal(UtcNow, payment.UpdatedOnUtc);
        Assert.Equal(UtcNow, order.PaidOnUtc);
        Assert.Equal(OrderStatus.Placed, order.Status);
    }

    [Theory]
    [InlineData(new[] { GatewayState.Failed }, PaymentStatus.Failed)]
    [InlineData(new[] { GatewayState.Cancelled }, PaymentStatus.Cancelled)]
    [InlineData(new[] { GatewayState.Cancelled, GatewayState.Failed }, PaymentStatus.Failed)]
    [InlineData(new[] { GatewayState.Failed, GatewayState.Open }, PaymentStatus.Pending)]
    [InlineData(new[] { GatewayState.Open }, PaymentStatus.Pending)]
    [InlineData(new GatewayState[0], PaymentStatus.Pending)]
    public void Record_Should_EndAnUnpaidAttempt_OnlyWhenNothingIsOpen(GatewayState[] states, PaymentStatus expected)
    {
        (Order order, Payment payment) = Attempt();

        OrderPaymentService.Record(order, payment, [.. states.Select(state => new GatewayTransaction(state, 100m, "BDT", false, null))], UtcNow);

        Assert.Equal(expected, payment.Status);
        Assert.Null(order.PaidOnUtc);
    }

    // The customer can pay a page again after it failed.
    [Theory]
    [InlineData(GatewayState.Failed)]
    [InlineData(GatewayState.Cancelled)]
    public void Record_Should_PayTheOrder_WhenAnEndedAttemptIsPaidAfterAll(GatewayState state)
    {
        (Order order, Payment payment) = Attempt();
        OrderPaymentService.Record(order, payment, [new GatewayTransaction(state, 100m, "BDT", false, null)], UtcNow);

        OrderPaymentService.Record(order, payment, [Paid("BANK1")], UtcNow);

        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.NotNull(order.PaidOnUtc);
    }

    [Theory]
    [InlineData(99, "BDT")]
    [InlineData(100, "USD")]
    [InlineData(null, "BDT")]
    [InlineData(100, null)]
    public void Record_Should_NotPay_WhenTheAmountOrCurrencyDiffers(int? amount, string? currency)
    {
        (Order order, Payment payment) = Attempt();

        OrderPaymentService.Record(order, payment, [new GatewayTransaction(GatewayState.Paid, amount, currency, false, "BANK1")], UtcNow);

        Assert.Equal(PaymentAttentionReason.AmountMismatch, payment.AttentionReason);
        Assert.Null(order.PaidOnUtc);
    }

    [Fact]
    public void Record_Should_HoldARiskyPayment()
    {
        (Order order, Payment payment) = Attempt();

        OrderPaymentService.Record(order, payment, [Paid("BANK1") with { IsRisky = true }], UtcNow);

        Assert.Equal(PaymentStatus.NeedsAttention, payment.Status);
        Assert.Equal(PaymentAttentionReason.RiskHold, payment.AttentionReason);
        Assert.Null(order.PaidOnUtc);
    }

    [Fact]
    public void Record_Should_CallAPaymentOfACancelledOrderLate()
    {
        (Order order, Payment payment) = Attempt();
        // No line's stock matters here.
        typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(order, OrderStatus.Cancelled);

        OrderPaymentService.Record(order, payment, [Paid("BANK1")], UtcNow);

        Assert.Equal(PaymentAttentionReason.LatePayment, payment.AttentionReason);
        Assert.Null(order.PaidOnUtc);
    }

    [Fact]
    public void Record_Should_CallAPaymentOfAPaidOrderADuplicate()
    {
        (Order order, Payment payment) = Attempt();
        // Paid by another attempt.
        typeof(Order).GetProperty(nameof(Order.PaidOnUtc))!.SetValue(order, PlacedOnUtc);

        OrderPaymentService.Record(order, payment, [Paid("BANK2")], UtcNow);

        Assert.Equal(PaymentAttentionReason.DuplicatePayment, payment.AttentionReason);
        Assert.Equal(PlacedOnUtc, order.PaidOnUtc);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Record_Should_CallTwoPaymentsUnderOneReferenceADuplicate(bool bothRisky, bool paid)
    {
        (Order order, Payment payment) = Attempt();

        OrderPaymentService.Record(
            order, payment, [Paid("BANK1") with { IsRisky = bothRisky }, Paid("BANK2") with { IsRisky = bothRisky }], UtcNow);

        Assert.Equal(PaymentAttentionReason.DuplicatePayment, payment.AttentionReason);
        Assert.Equal(paid, order.PaidOnUtc is not null);
    }

    [Fact]
    public void Record_Should_FlagASecondPayment_ThatAppearsAfterTheFirstWasRecorded()
    {
        (Order order, Payment payment) = Attempt();
        OrderPaymentService.Record(order, payment, [Paid("BANK1")], UtcNow);

        OrderPaymentService.Record(order, payment, [Paid("BANK2"), Paid("BANK1")], UtcNow.AddMinutes(1));

        Assert.Equal(PaymentAttentionReason.DuplicatePayment, payment.AttentionReason);
        Assert.Equal("BANK1", payment.GatewayId);
        Assert.Equal(UtcNow, order.PaidOnUtc);
    }

    // Among several tries, the sound one decides.
    [Fact]
    public void Record_Should_PayTheOrder_WhenOneTryFailedAndAnotherPaid()
    {
        (Order order, Payment payment) = Attempt();

        OrderPaymentService.Record(
            order, payment, [new GatewayTransaction(GatewayState.Failed, 100m, "BDT", false, "BANK0"), Paid("BANK1")], UtcNow);

        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal("BANK1", payment.GatewayId);
    }

    [Fact]
    public void Record_Should_ChangeNothing_WhenItIsDecidedAgain()
    {
        (Order order, Payment payment) = Attempt();
        OrderPaymentService.Record(order, payment, [Paid("BANK1")], UtcNow);

        OrderPaymentService.Record(order, payment, [Paid("BANK1")], UtcNow.AddMinutes(1));

        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(UtcNow, payment.UpdatedOnUtc);
        Assert.Equal(UtcNow, order.PaidOnUtc);
    }

    [Fact]
    public void Record_Should_LeaveAPaymentThatNeedsAttentionToTheAdmin()
    {
        (Order order, Payment payment) = Attempt();
        OrderPaymentService.Record(order, payment, [Paid("BANK1") with { IsRisky = true }], UtcNow);

        OrderPaymentService.Record(order, payment, [Paid("BANK1")], UtcNow.AddMinutes(1));

        Assert.Equal(PaymentAttentionReason.RiskHold, payment.AttentionReason);
        Assert.Null(order.PaidOnUtc);
    }

    [Fact]
    public void Accept_Should_PayTheOrder_WhenThePaymentWasHeldAsRisky()
    {
        (Order order, Payment payment) = Attempt();
        OrderPaymentService.Record(order, payment, [Paid("BANK1") with { IsRisky = true }], UtcNow);
        DateTime later = UtcNow.AddHours(1);

        Result result = OrderPaymentService.Accept(order, payment, Note("Called the customer"), later);

        Assert.True(result.IsSuccess);
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(PaymentAttentionReason.RiskHold, payment.AttentionReason);
        Assert.Equal("Called the customer", payment.Note?.Value);
        Assert.Equal(later, payment.UpdatedOnUtc);
        Assert.Equal(later, order.PaidOnUtc);
    }

    [Fact]
    public void Accept_Should_Fail_WhenThePaymentNeedsNoAttention()
    {
        (Order order, Payment payment) = Attempt();

        Result result = OrderPaymentService.Accept(order, payment, Note("note"), UtcNow);

        Assert.Equal(PaymentErrors.NoAttentionNeeded, result.Error);
        AssertStillUnpaid(order, payment, PaymentStatus.Pending);
    }

    [Fact]
    public void Accept_Should_Fail_ForAnotherReason()
    {
        (Order order, Payment payment) = Attempt();
        OrderPaymentService.Record(order, payment, [new GatewayTransaction(GatewayState.Paid, 99m, "BDT", false, "BANK1")], UtcNow);

        Result result = OrderPaymentService.Accept(order, payment, Note("note"), UtcNow);

        Assert.Equal(PaymentErrors.CannotAccept, result.Error);
        AssertStillUnpaid(order, payment, PaymentStatus.NeedsAttention);
    }

    [Fact]
    public void Accept_Should_Fail_WhenAnotherAttemptPaidTheOrder()
    {
        (Order order, Payment payment) = Attempt();
        OrderPaymentService.Record(order, payment, [Paid("BANK1") with { IsRisky = true }], UtcNow);
        typeof(Order).GetProperty(nameof(Order.PaidOnUtc))!.SetValue(order, PlacedOnUtc);

        Result result = OrderPaymentService.Accept(order, payment, Note("note"), UtcNow);

        Assert.Equal(OrderErrors.AlreadyPaid, result.Error);
        Assert.Equal(PaymentStatus.NeedsAttention, payment.Status);
        Assert.Equal(PlacedOnUtc, order.PaidOnUtc);
    }

    [Fact]
    public void Accept_Should_Fail_WhenTheOrderIsCancelled()
    {
        (Order order, Payment payment) = Attempt();
        OrderPaymentService.Record(order, payment, [Paid("BANK1") with { IsRisky = true }], UtcNow);
        typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(order, OrderStatus.Cancelled);

        Result result = OrderPaymentService.Accept(order, payment, Note("note"), UtcNow);

        Assert.Equal(OrderErrors.Cancelled, result.Error);
        AssertStillUnpaid(order, payment, PaymentStatus.NeedsAttention);
    }

    [Fact]
    public void MarkRefunded_Should_CloseThePaymentAndKeepItsReason()
    {
        (Order order, Payment payment) = Attempt();
        OrderPaymentService.Record(order, payment, [Paid("BANK1") with { IsRisky = true }], UtcNow);
        DateTime later = UtcNow.AddHours(1);

        Result result = payment.MarkRefunded(Note("Sent back"), later);

        Assert.True(result.IsSuccess);
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
        Assert.Equal(PaymentAttentionReason.RiskHold, payment.AttentionReason);
        Assert.Equal("Sent back", payment.Note?.Value);
        Assert.Equal(later, payment.UpdatedOnUtc);
        Assert.Null(order.PaidOnUtc);
    }

    [Fact]
    public void MarkRefunded_Should_Fail_WhenThePaymentNeedsNoAttention()
    {
        (Order order, Payment payment) = Attempt();
        OrderPaymentService.Record(order, payment, [Paid("BANK1")], UtcNow);

        Result result = payment.MarkRefunded(Note("note"), UtcNow);

        Assert.Equal(PaymentErrors.NoAttentionNeeded, result.Error);
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Null(payment.Note);
    }

    [Theory]
    [InlineData(23 * 60 + 59, PaymentStatus.Pending)]
    [InlineData(24 * 60, PaymentStatus.Failed)]
    public void Record_Should_FailAnAttemptThatIsADayOld_WhenNothingIsPaid(int ageInMinutes, PaymentStatus expected)
    {
        DateTime utcNow = PlacedOnUtc.AddMinutes(ageInMinutes);
        (Order order, Payment stillOpen) = Attempt();
        (Order otherOrder, Payment unknownToTheGateway) = Attempt();

        OrderPaymentService.Record(order, stillOpen, [new GatewayTransaction(GatewayState.Open, 100m, "BDT", false, null)], utcNow);
        OrderPaymentService.Record(otherOrder, unknownToTheGateway, [], utcNow);

        Assert.Equal(expected, stillOpen.Status);
        Assert.Equal(expected, unknownToTheGateway.Status);
    }

    [Fact]
    public void Record_Should_PayTheOrder_WhenAnAttemptThatIsADayOldIsPaid()
    {
        (Order order, Payment payment) = Attempt();

        OrderPaymentService.Record(order, payment, [Paid("BANK1")], PlacedOnUtc.AddDays(1));

        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
    }

    // Minutes since the attempt started, and when it was last asked about.
    [Theory]
    [InlineData(0, null, false)]
    [InlineData(1, null, true)]
    [InlineData(2, 1, true)]
    [InlineData(59, 58, true)]
    [InlineData(60, 59, false)]
    [InlineData(118, 59, false)]
    [InlineData(119, 59, true)]
    [InlineData(60, null, true)]
    [InlineData(3 * 24 * 60, 3 * 24 * 60 - 59, false)]
    [InlineData(3 * 24 * 60, 3 * 24 * 60 - 60, true)]
    public void IsDueToBeAsked_Should_BeEachTimeInTheFirstHour_ThenHourly(int age, int? lastAsked, bool expected)
    {
        (_, Payment payment) = Attempt();

        if (lastAsked is not null)
        {
            payment.Asked(PlacedOnUtc.AddMinutes(lastAsked.Value));
        }

        Assert.Equal(expected, payment.IsDueToBeAsked(PlacedOnUtc.AddMinutes(age)));
    }

    [Fact]
    public void Asked_Should_ChangeNothing_WhenTheAttemptEnded()
    {
        (Order order, Payment payment) = Attempt();
        OrderPaymentService.Record(order, payment, [Paid("BANK1")], UtcNow);

        payment.Asked(UtcNow);

        Assert.Null(payment.LastAskedOnUtc);
        Assert.False(payment.IsDueToBeAsked(UtcNow));
    }

    private static PaymentNote Note(string value) => PaymentNote.Create(value).Value;

    private static void AssertStillUnpaid(Order order, Payment payment, PaymentStatus status)
    {
        Assert.Equal(status, payment.Status);
        Assert.Null(payment.Note);
        Assert.Null(order.PaidOnUtc);
    }

    private static GatewayTransaction Paid(string gatewayId) => new(GatewayState.Paid, 100m, "BDT", false, gatewayId);

    private static (Order Order, Payment Payment) Attempt()
    {
        Product keyboard = OrderPlacementServiceTests.CreateProduct(100m, Currency.Bdt, quantity: 10);
        OrderCheckout checkout = OrderPlacementServiceTests.Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 100m)
            with { PaymentMethod = PaymentMethod.Online };

        Order order = OrderPlacementService.Place(
            UserId.New(),
            [(keyboard.Id, 1)],
            new Dictionary<ProductId, Product> { [keyboard.Id] = keyboard },
            coupon: null,
            checkout,
            PlacedOnUtc).Value;

        return (order, OrderPaymentService.Start(order, 0, TimeSpan.FromMinutes(30), PlacedOnUtc).Value);
    }
}
