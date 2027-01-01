using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.UnitTests.Orders;
using Ecommerce.Domain.Users;

namespace Ecommerce.Domain.UnitTests.Payments;

public class PaymentStartTests
{
    private static readonly DateTime PlacedOnUtc = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(30);

    [Fact]
    public void Start_Should_AddAPendingAttemptForTheOrdersTotal()
    {
        Order order = OnlineOrder();
        DateTime utcNow = PlacedOnUtc.AddMinutes(5);

        Payment payment = Payment.Start(order, Window, utcNow).Value;

        Assert.Equal(order.Id, payment.OrderId);
        Assert.Equal(order.TotalPrice, payment.Amount);
        Assert.NotSame(order.TotalPrice, payment.Amount);
        Assert.Equal(PaymentMethod.Online, payment.Method);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.Equal(utcNow, payment.CreatedOnUtc);
        Assert.Null(order.PaidOnUtc);
    }

    // The gateway takes at most 30 characters.
    [Fact]
    public void Start_Should_GiveEveryAttemptItsOwnReference()
    {
        Order order = OnlineOrder();

        string first = Payment.Start(order, Window, PlacedOnUtc).Value.Reference!;
        string second = Payment.Start(order, Window, PlacedOnUtc).Value.Reference!;

        Assert.Equal(30, first.Length);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Start_Should_Succeed_AtTheEndOfTheWindow()
    {
        Result<Payment> result = Payment.Start(OnlineOrder(), Window, PlacedOnUtc + Window);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Start_Should_Fail_AfterTheWindow()
    {
        Result<Payment> result = Payment.Start(OnlineOrder(), Window, PlacedOnUtc + Window + TimeSpan.FromSeconds(1));

        Assert.Equal(OrderErrors.PaymentWindowClosed, result.Error);
    }

    [Fact]
    public void Start_Should_Fail_ForACashOrder()
    {
        Order order = Order(PaymentMethod.CashOnDelivery);

        Result<Payment> result = Payment.Start(order, Window, PlacedOnUtc);

        Assert.Equal(OrderErrors.NotPayableOnline, result.Error);
    }

    [Fact]
    public void Start_Should_Fail_ForAPaidOrder()
    {
        Order order = OnlineOrder();
        // No operation of this release pays an online order.
        Set(order, nameof(Domain.Orders.Order.PaidOnUtc), PlacedOnUtc);

        Result<Payment> result = Payment.Start(order, Window, PlacedOnUtc);

        Assert.Equal(OrderErrors.AlreadyPaid, result.Error);
    }

    [Fact]
    public void Start_Should_Fail_ForACancelledOrder()
    {
        Order order = OnlineOrder();
        Set(order, nameof(Domain.Orders.Order.Status), OrderStatus.Cancelled);

        Result<Payment> result = Payment.Start(order, Window, PlacedOnUtc);

        Assert.Equal(OrderErrors.Cancelled, result.Error);
    }

    [Theory]
    [InlineData("CashOnDelivery", 101, true)]
    [InlineData("Online", 100, true)]
    [InlineData("Online", 101, false)]
    public void Place_Should_RefuseAnOnlineOrderBelowTheMinimum(string method, int minimum, bool placed)
    {
        Product keyboard = OrderPlacementServiceTests.CreateProduct(100m, Currency.Bdt, quantity: 10);
        OrderCheckout checkout = OrderPlacementServiceTests.Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 100m)
            with { PaymentMethod = Enum.Parse<PaymentMethod>(method), OnlineMinimum = minimum };

        Result<Order> result = OrderPlacementService.Place(
            UserId.New(),
            [(keyboard.Id, 1)],
            new Dictionary<ProductId, Product> { [keyboard.Id] = keyboard },
            coupon: null,
            checkout,
            PlacedOnUtc);

        Assert.Equal(placed, result.IsSuccess);
        Assert.Equal(placed ? 9 : 10, keyboard.Quantity);

        if (!placed)
        {
            Assert.Equal(OrderErrors.BelowOnlineMinimum, result.Error);
        }
    }

    [Fact]
    public void Fail_Should_EndAPendingAttempt()
    {
        Payment payment = Payment.Start(OnlineOrder(), Window, PlacedOnUtc).Value;
        DateTime utcNow = PlacedOnUtc.AddSeconds(10);

        payment.Fail(utcNow);

        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.Equal(utcNow, payment.UpdatedOnUtc);
    }

    private static Order OnlineOrder() => Order(PaymentMethod.Online);

    private static Order Order(PaymentMethod paymentMethod)
    {
        Product keyboard = OrderPlacementServiceTests.CreateProduct(100m, Currency.Bdt, quantity: 10);
        OrderCheckout checkout = OrderPlacementServiceTests.Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 100m)
            with { PaymentMethod = paymentMethod };

        return OrderPlacementService.Place(
            UserId.New(),
            [(keyboard.Id, 1)],
            new Dictionary<ProductId, Product> { [keyboard.Id] = keyboard },
            coupon: null,
            checkout,
            PlacedOnUtc).Value;
    }

    // For states no operation of this release leads to.
    private static void Set(Order order, string property, object? value)
    {
        typeof(Order).GetProperty(property)!.SetValue(order, value);
    }
}
