using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Users;

namespace Ecommerce.Domain.UnitTests.Orders;

// Every step, tried from every status.
public class OrderStatusStepTests
{
    private static readonly DateTime PlacedOnUtc = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime LaterUtc = PlacedOnUtc.AddDays(1);

    [Theory]
    [InlineData(OrderStatus.Placed, OrderStatus.Packed)]
    [InlineData(OrderStatus.Packed, OrderStatus.Shipped)]
    [InlineData(OrderStatus.Shipped, OrderStatus.Delivered)]
    public void Step_Should_MoveTheOrderOneStep(OrderStatus from, OrderStatus to)
    {
        (Order order, _) = OrderIn(from);

        Result result = Step(order, to);

        Assert.True(result.IsSuccess);
        Assert.Equal(to, order.Status);
        Assert.Equal(LaterUtc, order.UpdatedOnUtc);
        Assert.Equal(LaterUtc, TimeOf(order, to));
    }

    [Theory]
    [InlineData(OrderStatus.Packed)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    public void Step_Should_ChangeNothing_WhenTheOrderIsOnThatStep(OrderStatus status)
    {
        (Order order, _) = OrderIn(status);
        DateTime? updatedOnUtc = order.UpdatedOnUtc;
        DateTime? reachedOnUtc = TimeOf(order, status);

        Result result = Step(order, status);

        Assert.True(result.IsSuccess);
        Assert.Equal(status, order.Status);
        Assert.Equal(updatedOnUtc, order.UpdatedOnUtc);
        Assert.Equal(reachedOnUtc, TimeOf(order, status));
    }

    [Theory]
    [InlineData(OrderStatus.Placed, OrderStatus.Shipped)]
    [InlineData(OrderStatus.Placed, OrderStatus.Delivered)]
    [InlineData(OrderStatus.Packed, OrderStatus.Delivered)]
    [InlineData(OrderStatus.Shipped, OrderStatus.Packed)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Packed)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Shipped)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Packed)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Shipped)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Delivered)]
    public void Step_Should_Fail_WhenItSkipsAStepOrGoesBack(OrderStatus from, OrderStatus to)
    {
        (Order order, _) = OrderIn(from);

        Result result = Step(order, to);

        Assert.Equal(OrderErrors.InvalidStatusChange, result.Error);
        Assert.Equal(from, order.Status);
    }

    [Theory]
    [InlineData(OrderStatus.Placed, true)]
    [InlineData(OrderStatus.Packed, false)]
    [InlineData(OrderStatus.Shipped, false)]
    [InlineData(OrderStatus.Delivered, false)]
    [InlineData(OrderStatus.Cancelled, true)]
    public void Cancel_Should_LetACustomerCancelOnlyAPlacedOrder(OrderStatus from, bool allowed)
    {
        (Order order, Product keyboard) = OrderIn(from);

        Result result = OrderCancellationService.Cancel(order, Loaded(keyboard), coupon: null, LaterUtc);

        AssertCancel(allowed, from, result, order, keyboard);
    }

    [Theory]
    [InlineData(OrderStatus.Placed, true)]
    [InlineData(OrderStatus.Packed, true)]
    [InlineData(OrderStatus.Shipped, true)]
    [InlineData(OrderStatus.Delivered, false)]
    [InlineData(OrderStatus.Cancelled, true)]
    public void CancelAsAdmin_Should_CancelAnUnpaidOrderThatIsNotDelivered(OrderStatus from, bool allowed)
    {
        (Order order, Product keyboard) = OrderIn(from);

        Result result = OrderCancellationService.CancelAsAdmin(order, Loaded(keyboard), coupon: null, LaterUtc);

        AssertCancel(allowed, from, result, order, keyboard);
    }

    [Theory]
    [InlineData(OrderStatus.Placed)]
    [InlineData(OrderStatus.Packed)]
    [InlineData(OrderStatus.Shipped)]
    public void Cancel_Should_Fail_WhenTheOrderIsPaid(OrderStatus status)
    {
        (Order order, Product keyboard) = OrderIn(status);
        MarkPaid(order);

        Result byCustomer = OrderCancellationService.Cancel(order, Loaded(keyboard), coupon: null, LaterUtc);
        Result byAdmin = OrderCancellationService.CancelAsAdmin(order, Loaded(keyboard), coupon: null, LaterUtc);

        Assert.Equal(OrderErrors.CannotCancel, byCustomer.Error);
        Assert.Equal(OrderErrors.CannotCancel, byAdmin.Error);
        Assert.Equal(status, order.Status);
        Assert.Equal(7, keyboard.Quantity);
    }

    [Fact]
    public void Pack_Should_Fail_WhenAnOnlineOrderIsNotPaid()
    {
        (Order order, _) = OrderIn(OrderStatus.Placed, PaymentMethod.Online);

        Result result = order.Pack(LaterUtc);

        Assert.Equal(OrderErrors.NotPaid, result.Error);
        Assert.Equal(OrderStatus.Placed, order.Status);
    }

    [Fact]
    public void Pack_Should_Succeed_WhenAnOnlineOrderIsPaid()
    {
        (Order order, _) = OrderIn(OrderStatus.Placed, PaymentMethod.Online);
        MarkPaid(order);

        Result result = order.Pack(LaterUtc);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Packed, order.Status);
    }

    [Fact]
    public void Pack_Should_Fail_WhenTheOrderHasNoAddress()
    {
        (Order order, _) = OrderIn(OrderStatus.Placed);
        Set(order, nameof(Order.ShippingAddress), null);

        Result result = order.Pack(LaterUtc);

        Assert.Equal(OrderErrors.NoAddress, result.Error);
        Assert.Equal(OrderStatus.Placed, order.Status);
    }

    // A keyboard with 10 in stock, 3 of them in a new order that is then brought to the status.
    private static (Order Order, Product Keyboard) OrderIn(OrderStatus status, PaymentMethod paymentMethod = PaymentMethod.CashOnDelivery)
    {
        Product keyboard = OrderPlacementServiceTests.CreateProduct(100m, Currency.Bdt, quantity: 10);
        OrderCheckout checkout = OrderPlacementServiceTests.Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 300m)
            with { PaymentMethod = paymentMethod };

        Order order = OrderPlacementService.Place(UserId.New(), [(keyboard.Id, 3)], Loaded(keyboard), coupon: null, checkout, PlacedOnUtc).Value;

        if (status == OrderStatus.Cancelled)
        {
            Assert.True(OrderCancellationService.Cancel(order, Loaded(keyboard), coupon: null, PlacedOnUtc).IsSuccess);

            return (order, keyboard);
        }

        if (status is OrderStatus.Packed or OrderStatus.Shipped or OrderStatus.Delivered)
        {
            Assert.True(order.Pack(PlacedOnUtc).IsSuccess);
        }

        if (status is OrderStatus.Shipped or OrderStatus.Delivered)
        {
            Assert.True(order.Ship(PlacedOnUtc).IsSuccess);
        }

        if (status == OrderStatus.Delivered)
        {
            Assert.True(OrderDeliveryService.Deliver(order, PlacedOnUtc).IsSuccess);
        }

        return (order, keyboard);
    }

    private static Result Step(Order order, OrderStatus to)
    {
        return to switch
        {
            OrderStatus.Packed => order.Pack(LaterUtc),
            OrderStatus.Shipped => order.Ship(LaterUtc),
            OrderStatus.Delivered => OrderDeliveryService.Deliver(order, LaterUtc),
            _ => throw new ArgumentOutOfRangeException(nameof(to), to, null),
        };
    }

    private static DateTime? TimeOf(Order order, OrderStatus status)
    {
        return status switch
        {
            OrderStatus.Packed => order.PackedOnUtc,
            OrderStatus.Shipped => order.ShippedOnUtc,
            OrderStatus.Delivered => order.DeliveredOnUtc,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };
    }

    // Cancelling a cancelled order succeeds and gives nothing back again.
    private static void AssertCancel(bool allowed, OrderStatus from, Result result, Order order, Product keyboard)
    {
        if (allowed)
        {
            Assert.True(result.IsSuccess);
            Assert.Equal(OrderStatus.Cancelled, order.Status);
            Assert.Equal(from == OrderStatus.Cancelled ? PlacedOnUtc : LaterUtc, order.CancelledOnUtc);
            Assert.Equal(10, keyboard.Quantity);
        }
        else
        {
            Assert.Equal(OrderErrors.CannotCancel, result.Error);
            Assert.Equal(from, order.Status);
            Assert.Equal(7, keyboard.Quantity);
        }
    }

    // Only a payment gateway will mark an online order paid, so the test sets it itself.
    private static void MarkPaid(Order order)
    {
        Set(order, nameof(Order.PaidOnUtc), PlacedOnUtc);
    }

    // For states no operation of this release leads to.
    private static void Set(Order order, string property, object? value)
    {
        typeof(Order).GetProperty(property)!.SetValue(order, value);
    }

    private static Dictionary<ProductId, Product> Loaded(Product product)
    {
        return new Dictionary<ProductId, Product> { [product.Id] = product };
    }
}
