namespace Ecommerce.Domain.Shop;

public record ShopImageId(Guid Value)
{
    public static ShopImageId New() => new(Guid.CreateVersion7());
}
