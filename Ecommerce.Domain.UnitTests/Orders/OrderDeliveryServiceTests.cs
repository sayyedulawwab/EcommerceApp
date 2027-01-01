using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Users;

namespace Ecommerce.Domain.UnitTests.Orders;

public class OrderDeliveryServiceTests
{
    private static readonly DateTime PlacedOnUtc = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DeliveredOnUtc = PlacedOnUtc.AddDays(3);

    [Theory]
    [InlineData(null, 300)]
    // A cash order that costs nothing, here with a coupon of 100 percent and no fee, is still recorded as paid.
    [InlineData(100, 0)]
    public void Deliver_Should_RecordTheCashAndMarkTheOrderPaid(int? percentOff, int total)
    {
        Order order = Shipped(percentOff: percentOff);

        Result<Payment?> result = OrderDeliveryService.Deliver(order, DeliveredOnUtc);

        Payment payment = Assert.IsType<Payment>(result.Value);
        Assert.Equal(order.Id, payment.OrderId);
        Assert.Equal(PaymentMethod.CashOnDelivery, payment.Method);
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(new Money(total, Currency.Bdt), payment.Amount);
        Assert.Equal(DeliveredOnUtc, payment.CreatedOnUtc);
        Assert.Null(payment.Reference);
        Assert.Null(payment.AttentionReason);
        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Equal(DeliveredOnUtc, order.PaidOnUtc);
    }

    [Fact]
    public void Deliver_Should_RecordNothing_WhenTheOrderIsAlreadyDelivered()
    {
        Order order = Shipped();
        Assert.True(OrderDeliveryService.Deliver(order, DeliveredOnUtc).IsSuccess);

        Result<Payment?> result = OrderDeliveryService.Deliver(order, DeliveredOnUtc.AddDays(1));

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(DeliveredOnUtc, order.PaidOnUtc);
    }

    [Fact]
    public void Deliver_Should_RecordNoCash_WhenTheOrderWasPaidOnline()
    {
        // Only a payment gateway will mark an online order paid, so the test sets it itself.
        Order order = Placed(PaymentMethod.Online);
        typeof(Order).GetProperty(nameof(Order.PaidOnUtc))!.SetValue(order, PlacedOnUtc);
        Ship(order);

        Result<Payment?> result = OrderDeliveryService.Deliver(order, DeliveredOnUtc);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Equal(PlacedOnUtc, order.PaidOnUtc);
    }

    [Fact]
    public void Deliver_Should_RecordNothing_WhenTheOrderIsNotShipped()
    {
        Order order = Placed();

        Result<Payment?> result = OrderDeliveryService.Deliver(order, DeliveredOnUtc);

        Assert.Equal(OrderErrors.InvalidStatusChange, result.Error);
        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Null(order.PaidOnUtc);
    }

    // An order of three keyboards at 100, without a delivery fee.
    private static Order Placed(PaymentMethod paymentMethod = PaymentMethod.CashOnDelivery, int? percentOff = null)
    {
        Product keyboard = OrderPlacementServiceTests.CreateProduct(100m, Currency.Bdt, quantity: 10);
        Coupon? coupon = percentOff is null ? null : OrderPlacementServiceTests.CreateCoupon(percentOff.Value, maxRedemptions: 1);
        decimal total = 300m - (coupon?.CalculateDiscount(new Money(300m, Currency.Bdt)).Amount ?? 0m);
        OrderCheckout checkout = OrderPlacementServiceTests.Checkout(Market.Bangladesh, fee: 0m, total)
            with { PaymentMethod = paymentMethod };

        return OrderPlacementService.Place(
            UserId.New(), [(keyboard.Id, 3)], new Dictionary<ProductId, Product> { [keyboard.Id] = keyboard }, coupon, checkout, PlacedOnUtc).Value;
    }

    private static Order Shipped(int? percentOff = null)
    {
        Order order = Placed(percentOff: percentOff);
        Ship(order);

        return order;
    }

    private static void Ship(Order order)
    {
        Assert.True(order.Pack(PlacedOnUtc).IsSuccess);
        Assert.True(order.Ship(PlacedOnUtc).IsSuccess);
    }
}
