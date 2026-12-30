namespace Ecommerce.API.Controllers.Products;

// Bound from the query string. The validator requires CategoryId.
public record GetProductFiltersRequest
{
    public Guid? CategoryId { get; init; }
    public string? Market { get; init; }
}
