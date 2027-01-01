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

    // Internal so an order is only cancelled through OrderCancellationService, which also gives back the stock and the coupon.
    internal Result Cancel(DateTime utcNow)
    {
        if (Status != OrderStatus.Placed)
        {
            return Result.Failure(OrderErrors.CannotCancel);
        }

        Status = OrderStatus.Cancelled;
        CancelledOnUtc = utcNow;
        UpdatedOnUtc = utcNow;

        return Result.Success();
    }
}
