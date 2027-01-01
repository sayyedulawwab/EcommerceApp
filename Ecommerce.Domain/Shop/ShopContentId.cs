namespace Ecommerce.Domain.Shop;

public record ShopContentId(Guid Value)
{
    // The only id there can be: the database refuses a row with any other, so there is never a second one.
    public static readonly ShopContentId Only = new(new Guid("00000000-0000-0000-0000-000000000001"));
}
