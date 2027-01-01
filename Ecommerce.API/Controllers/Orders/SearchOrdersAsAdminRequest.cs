namespace Ecommerce.API.Controllers.Orders;

public record SearchOrdersAsAdminRequest
{
    public string? Status { get; init; }
    public bool? Paid { get; init; }
    public bool? NeedsAttention { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
}
