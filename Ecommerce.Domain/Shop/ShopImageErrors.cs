using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Shop;

public static class ShopImageErrors
{
    public static readonly Error NotFound = new(
        "ShopImage.NotFound",
        "The picture was not found",
        HttpStatusCode.NotFound);

    public static readonly Error TooLarge = new(
        "ShopImage.TooLarge",
        "A picture can't be larger than 5 MB",
        HttpStatusCode.RequestEntityTooLarge);
}
