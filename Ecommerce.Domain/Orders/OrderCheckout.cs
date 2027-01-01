using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.Orders;

// What the customer chose at checkout. ExpectedTotal is the total they were shown.
// ClientOrderId is the client's own id of this order, the same on every retry.
// OnlineMinimum is the smallest total that can be paid online in this market.
public sealed record OrderCheckout(
    Market Market,
    PaymentMethod PaymentMethod,
    Address Address,
    decimal DeliveryFee,
    decimal ExpectedTotal,
    Guid ClientOrderId,
    decimal OnlineMinimum = 0);
