namespace Ecommerce.Application.Orders.PlaceOrder;

public sealed class PlacedOrderResponse
{
    public required Guid Id { get; init; }
    // True when an earlier request placed this order and nothing was placed now.
    public bool IsRepeat { get; init; }
}
