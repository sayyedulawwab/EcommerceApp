using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Products;

public static class ProductImageErrors
{
    public static readonly Error NotFound = new(
        "ProductImage.NotFound",
        "The picture was not found",
        HttpStatusCode.NotFound);

    public static readonly Error TooLarge = new(
        "ProductImage.TooLarge",
        "A picture can't be larger than 5 MB",
        HttpStatusCode.RequestEntityTooLarge);

    public static readonly Error LimitReached = new(
        "ProductImage.LimitReached",
        "A product can have at most 5 pictures",
        HttpStatusCode.Conflict);

    // Two uploads at the same moment chose the same place.
    public static readonly Error PositionTaken = new(
        "ProductImage.PositionTaken",
        "Another picture was added at the same time. Try again",
        HttpStatusCode.Conflict);
}
