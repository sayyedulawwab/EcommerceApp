using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders.Events;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Users;

namespace Ecommerce.Domain.Orders;
public sealed class Order : AggregateRoot<OrderId>
{
    private readonly List<OrderItem> _orderItems = [];

    private Order(OrderId id, UserId userId, OrderStatus status, DateTime createdOnUtc) : base(id)
    {
        UserId = userId;
        Status = status;
        CreatedOnUtc = createdOnUtc;
    }

    #pragma warning disable CS8618 // Used by EF Core to materialize the entity
    private Order()
    {
    }
    #pragma warning restore CS8618

    public UserId UserId { get; private set; }
    // What the customer pays: the sum of the lines minus the discount, plus the delivery fee.
    public Money TotalPrice { get; private set; } = null!;
    public Money Discount { get; private set; } = null!;
    // In the currency of TotalPrice.
    public decimal DeliveryFee { get; private set; }
    public CouponId? CouponId { get; private set; }
    // Null for an order placed before orders had a market: PlacedIn answers for it.
    public Market? Market { get; private set; }
    public PaymentMethod PaymentMethod { get; private set; }
    // Null for an order placed before orders had an address.
    public Address? ShippingAddress { get; private set; }
    // A user has one order for each. Null for an order placed before clients sent one.
    public Guid? ClientOrderId { get; private set; }
    public OrderStatus Status { get; private set; }
    public DateTime CreatedOnUtc { get; private set; }
    public DateTime? UpdatedOnUtc { get; private set; }
    // Null until the money has been received.
    public DateTime? PaidOnUtc { get; private set; }
    public DateTime? PackedOnUtc { get; private set; }
    public DateTime? ShippedOnUtc { get; private set; }
    public DateTime? DeliveredOnUtc { get; private set; }
    public DateTime? CancelledOnUtc { get; private set; }
    public IReadOnlyList<OrderItem> OrderItems => _orderItems;

    // An order without a market took the currency of its products, which names the market.
    public Market PlacedIn => Market ?? (TotalPrice.Currency == Currency.Usd ? Shared.Market.International : Shared.Market.Bangladesh);

    // Internal so an order is only placed through OrderPlacementService, which also takes the stock and the coupon use.
    // The amounts are the quote's: nothing is added up here. A new order is always a placed order, so the event
    // below always matches its status.
    internal static Order Create(UserId userId, OrderQuote quote, OrderCheckout checkout, CouponId? couponId, DateTime utcNow)
    {
        var order = new Order(OrderId.New(), userId, OrderStatus.Placed, utcNow)
        {
            TotalPrice = quote.Total,
            Discount = quote.Discount,
            DeliveryFee = quote.DeliveryFee.Amount,
            CouponId = couponId,
            Market = checkout.Market,
            PaymentMethod = checkout.PaymentMethod,
            ShippingAddress = checkout.Address,
            ClientOrderId = checkout.ClientOrderId,
        };

        foreach (OrderQuoteLine line in quote.Lines)
        {
            order._orderItems.Add(OrderItem.Create(order.Id, line.Product!, line.UnitPrice!, line.Quantity, utcNow));
        }

        order.RecordDomainEvent(new OrderPlacedDomainEvent(order.Id));

        return order;
    }

    // An order moves Placed -> Packed -> Shipped -> Delivered, one step at a time. Repeating the step it is on
    // succeeds and changes nothing, so a retried request is safe.
    public Result Pack(DateTime utcNow)
    {
        if (Status == OrderStatus.Packed)
        {
            return Result.Success();
        }

        if (Status != OrderStatus.Placed)
        {
            return Result.Failure(OrderErrors.InvalidStatusChange);
        }

        if (ShippingAddress is null)
        {
            return Result.Failure(OrderErrors.NoAddress);
        }

        if (PaymentMethod == PaymentMethod.Online && PaidOnUtc is null)
        {
            return Result.Failure(OrderErrors.NotPaid);
        }

        MoveTo(OrderStatus.Packed, utcNow);
        PackedOnUtc = utcNow;

        return Result.Success();
    }

    public Result Ship(DateTime utcNow)
    {
        if (Status == OrderStatus.Shipped)
        {
            return Result.Success();
        }

        if (Status != OrderStatus.Packed)
        {
            return Result.Failure(OrderErrors.InvalidStatusChange);
        }

        MoveTo(OrderStatus.Shipped, utcNow);
        ShippedOnUtc = utcNow;

        return Result.Success();
    }

    // Internal so an order is only delivered through OrderDeliveryService, which also records the cash.
    internal Result Deliver(DateTime utcNow)
    {
        if (Status == OrderStatus.Delivered)
        {
            return Result.Success();
        }

        if (Status != OrderStatus.Shipped)
        {
            return Result.Failure(OrderErrors.InvalidStatusChange);
        }

        MoveTo(OrderStatus.Delivered, utcNow);
        DeliveredOnUtc = utcNow;

        return Result.Success();
    }

    // A payment that starts, or is held as risky, writes the order's row, which has a concurrency token. So of two
    // starts at the same moment, or one of these and a cancellation, only one is saved: no start gets past the limit
    // or begins on a cancelled order, and no order expires at the moment its payment is held.
    internal void PaymentChanged(DateTime utcNow)
    {
        UpdatedOnUtc = utcNow;
    }

    // Internal so an order is only marked paid together with the payment that paid it.
    internal void MarkPaid(DateTime utcNow)
    {
        PaidOnUtc = utcNow;
        UpdatedOnUtc = utcNow;
    }

    // Cancelling is internal so an order is only cancelled through OrderCancellationService, which also gives back
    // the stock and the coupon. A paid order is never cancelled: there are no refunds.

    // A customer can cancel only while nothing has been done with the order.
    internal Result Cancel(DateTime utcNow)
    {
        return CancelWhen(Status == OrderStatus.Placed, utcNow);
    }

    // An admin can also cancel a packed or shipped order, for example when the delivery was refused.
    internal Result CancelAsAdmin(DateTime utcNow)
    {
        return CancelWhen(Status is OrderStatus.Placed or OrderStatus.Packed or OrderStatus.Shipped, utcNow);
    }

    private Result CancelWhen(bool statusAllowsIt, DateTime utcNow)
    {
        if (!statusAllowsIt || PaidOnUtc is not null)
        {
            return Result.Failure(OrderErrors.CannotCancel);
        }

        MoveTo(OrderStatus.Cancelled, utcNow);
        CancelledOnUtc = utcNow;

        return Result.Success();
    }

    private void MoveTo(OrderStatus status, DateTime utcNow)
    {
        Status = status;
        UpdatedOnUtc = utcNow;
    }
}
