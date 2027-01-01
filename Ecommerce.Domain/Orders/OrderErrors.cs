using System.Net;
using Ecommerce.Domain.Abstractions;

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

    // A paid or delivered order needs a refund, so it can't be cancelled here.
    public static readonly Error CannotCancel = new(
        "Order.CannotCancel",
        "Only an order that is placed and not paid yet can be cancelled",
        HttpStatusCode.Conflict);
}
