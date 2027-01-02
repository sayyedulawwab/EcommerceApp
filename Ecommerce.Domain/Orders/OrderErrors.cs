using System.Net;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Payments;

namespace Ecommerce.Domain.Orders;
public static class OrderErrors
{
    public static readonly Error NotFound = new(
        "Order.NotFound",
        "The order with the specified identifier was not found",
        HttpStatusCode.NotFound);

    public static readonly Error Empty = new(
        "Order.Empty",
        "An order must have at least one item",
        HttpStatusCode.BadRequest);

    public static readonly Error InvalidQuantity = new(
        "Order.InvalidQuantity",
        "The order item quantity must be greater than zero",
        HttpStatusCode.BadRequest);

    public static readonly Error TooManyItems = new(
        "Order.TooManyItems",
        $"An order can have at most {OrderQuoteCalculator.MaxItems} items",
        HttpStatusCode.BadRequest);

    public static readonly Error EmptyClientOrderId = new(
        "Order.EmptyClientOrderId",
        "The client order id can't be empty",
        HttpStatusCode.BadRequest);

    public static readonly Error PaymentMethodNotAvailable = new(
        "Order.PaymentMethodNotAvailable",
        "This payment method isn't available in this market",
        HttpStatusCode.BadRequest);

    public static readonly Error CountryNotInMarket = new(
        "Order.CountryNotInMarket",
        "This market doesn't deliver to the address's country",
        HttpStatusCode.BadRequest);

    public static readonly Error TotalTooLarge = new(
        "Order.TotalTooLarge",
        "The order total is too large",
        HttpStatusCode.BadRequest);

    // The price, the discount or the delivery fee moved since the customer was shown the total.
    public static readonly Error TotalChanged = new(
        "Order.TotalChanged",
        "The total has changed. Check the new total and place the order again",
        HttpStatusCode.Conflict);

    // A paid or delivered order would need a refund, and there are none. Once an order is packed, only an admin can
    // cancel it.
    public static readonly Error CannotCancel = new(
        "Order.CannotCancel",
        "An order can't be cancelled once it is paid or delivered, and a customer can't cancel it once it is packed",
        HttpStatusCode.Conflict);

    public static readonly Error InvalidStatusChange = new(
        "Order.InvalidStatusChange",
        "An order moves one step at a time: placed, packed, shipped, delivered",
        HttpStatusCode.Conflict);

    public static readonly Error NotPaid = new(
        "Order.NotPaid",
        "An online order can be packed only after it is paid",
        HttpStatusCode.Conflict);

    public static readonly Error NoAddress = new(
        "Order.NoAddress",
        "This order has no address, so it can't be packed. It can only be cancelled",
        HttpStatusCode.Conflict);

    public static readonly Error BelowOnlineMinimum = new(
        "Order.BelowOnlineMinimum",
        "The total is too small to pay online. Add another item or choose another way to pay",
        HttpStatusCode.BadRequest);

    public static readonly Error NotPayableOnline = new(
        "Order.NotPayableOnline",
        "This order is paid on delivery, not online",
        HttpStatusCode.Conflict);

    public static readonly Error AlreadyPaid = new(
        "Order.AlreadyPaid",
        "This order is already paid",
        HttpStatusCode.Conflict);

    public static readonly Error Cancelled = new(
        "Order.Cancelled",
        "This order is cancelled",
        HttpStatusCode.Conflict);

    public static readonly Error PaymentWindowClosed = new(
        "Order.PaymentWindowClosed",
        "The time to pay for this order is over. Place a new order",
        HttpStatusCode.Conflict);

    public static readonly Error TooManyPaymentAttempts = new(
        "Order.TooManyPaymentAttempts",
        $"Paying for this order was tried {Payment.MaxPerOrder} times, which is the most. Place a new order",
        HttpStatusCode.Conflict);
}
