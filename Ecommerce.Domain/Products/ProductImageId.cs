namespace Ecommerce.Domain.Products;

public record ProductImageId(Guid Value)
{
    public static ProductImageId New() => new(Guid.CreateVersion7());
}
