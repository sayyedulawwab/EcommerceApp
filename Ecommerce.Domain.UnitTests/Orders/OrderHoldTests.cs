using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Users;

namespace Ecommerce.Domain.UnitTests.Orders;

// How long an unpaid online order keeps its stock. The window to pay is 30 minutes.
public class OrderHoldTests
{
    private static readonly DateTime PlacedOnUtc = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(30);

    [Theory]
    [InlineData(29 * 60, false)]
    [InlineData(30 * 60, false)]
    [InlineData(30 * 60 + 1, true)]
    public void IsHoldOver_Should_BeThirtyMinutesAfterTheOrder_WithoutAnAttempt(int seconds, bool expected)
    {
        Order order = PlaceOrder();

        Assert.Equal(expected, OrderCancellationService.IsHoldOver(order, [], Window, PlacedOnUtc.AddSeconds(seconds)));
    }

    [Theory]
    [InlineData(31, false)]
    [InlineData(55, false)]
    [InlineData(56, true)]
    public void IsHoldOver_Should_BeThirtyMinutesAfterTheLatestAttempt(int minutes, bool expected)
    {
        Order order = PlaceOrder();
        Payment first = StartPayment(order, afterMinutes: 1);
        Payment latest = StartPayment(order, afterMinutes: 25);

        Assert.Equal(expected, OrderCancellationService.IsHoldOver(order, [latest, first], Window, PlacedOnUtc.AddMinutes(minutes)));
    }

    [Theory]
    [InlineData(PaymentMethod.CashOnDelivery, OrderStatus.Placed, false)]
    [InlineData(PaymentMethod.Online, OrderStatus.Packed, false)]
    [InlineData(PaymentMethod.Online, OrderStatus.Cancelled, false)]
    [InlineData(PaymentMethod.Online, OrderStatus.Placed, true)]
    public void IsHoldOver_Should_BeFalse_ForAnOrderThatNeverExpires(PaymentMethod method, OrderStatus status, bool paid)
    {
        Order order = PlaceOrder(method);
        typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(order, status);
        typeof(Order).GetProperty(nameof(Order.PaidOnUtc))!.SetValue(order, paid ? PlacedOnUtc : null);

        Assert.False(OrderCancellationService.IsHoldOver(order, [], Window, PlacedOnUtc.AddDays(1)));
    }

    [Fact]
    public void IsHoldOver_Should_WaitForTheAdmin_WhenAPaymentIsHeldAsRisky()
    {
        Order order = PlaceOrder();
        Payment payment = StartPayment(order, afterMinutes: 1);
        DateTime muchLater = PlacedOnUtc.AddDays(1);
        OrderPaymentService.Record(order, payment, [new GatewayTransaction(GatewayState.Paid, 100m, "BDT", IsRisky: true, "BANK1")], PlacedOnUtc.AddMinutes(2));

        bool whileHeld = OrderCancellationService.IsHoldOver(order, [payment], Window, muchLater);
        payment.MarkRefunded(PaymentNote.Create("Sent back").Value, muchLater);

        Assert.False(whileHeld);
        Assert.True(OrderCancellationService.IsHoldOver(order, [payment], Window, muchLater));
    }

    // Only a risky payment can still pay the order. With a wrong amount, for example, the money goes back.
    [Fact]
    public void IsHoldOver_Should_BeTrue_WhenAPaymentNeedsAttentionForAnotherReason()
    {
        Order order = PlaceOrder();
        Payment payment = StartPayment(order, afterMinutes: 1);
        OrderPaymentService.Record(order, payment, [new GatewayTransaction(GatewayState.Paid, 99m, "BDT", IsRisky: false, "BANK1")], PlacedOnUtc.AddMinutes(2));

        Assert.True(OrderCancellationService.IsHoldOver(order, [payment], Window, PlacedOnUtc.AddMinutes(32)));
    }

    private static Payment StartPayment(Order order, int afterMinutes) =>
        OrderPaymentService.Start(order, 0, Window, PlacedOnUtc.AddMinutes(afterMinutes)).Value;

    private static Order PlaceOrder(PaymentMethod method = PaymentMethod.Online)
    {
        Product keyboard = OrderPlacementServiceTests.CreateProduct(100m, Currency.Bdt, quantity: 10);
        OrderCheckout checkout = OrderPlacementServiceTests.Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 100m)
            with { PaymentMethod = method };

        return OrderPlacementService.Place(
            UserId.New(),
            [(keyboard.Id, 1)],
            new Dictionary<ProductId, Product> { [keyboard.Id] = keyboard },
            coupon: null,
            checkout,
            PlacedOnUtc).Value;
    }
}
