namespace Ecommerce.Domain.Orders;

public enum OrderStatus
{
    // Stored as numbers. 2 and 3 were statuses that no release ever set; don't use them again.
    Placed = 1,
    Delivered = 4,
    Cancelled = 5,
    Packed = 6,
    Shipped = 7,
}
