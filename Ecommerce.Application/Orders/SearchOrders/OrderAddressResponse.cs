namespace Ecommerce.Application.Orders.SearchOrders;

public sealed class OrderAddressResponse
{
    public required string FullName { get; init; }
    public required string Phone { get; init; }
    public required string Line1 { get; init; }
    public string? Line2 { get; init; }
    public required string City { get; init; }
    public string? PostalCode { get; init; }
    public required string Country { get; init; }
}
