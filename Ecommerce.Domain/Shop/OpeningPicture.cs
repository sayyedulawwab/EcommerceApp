using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Shop;

// The large picture the home page opens with: one for wide screens, optionally another one for phones, and the
// price tags on it. A product has at most one tag.
public record OpeningPicture
{
    public const int MaxTags = 5;

    public const decimal MaxPosition = 100;

    public static readonly Error Invalid = new(
        "OpeningPicture.Invalid",
        "The opening picture can have at most 5 price tags, one per product, at positions from 0 to 100, with phone positions exactly when there is a phone picture",
        HttpStatusCode.BadRequest);

    private OpeningPicture(ShopImageId imageId, ShopImageId? phoneImageId, IReadOnlyList<PriceTag> tags)
    {
        ImageId = imageId;
        PhoneImageId = phoneImageId;
        Tags = tags;
    }

    public ShopImageId ImageId { get; }
    public ShopImageId? PhoneImageId { get; }
    public IReadOnlyList<PriceTag> Tags { get; }

    public static Result<OpeningPicture> Create(ShopImageId imageId, ShopImageId? phoneImageId, IReadOnlyList<PriceTag> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        bool onPhone = phoneImageId is not null;

        if (tags.Count > MaxTags
            || tags.Select(tag => tag.ProductId).Distinct().Count() != tags.Count
            || tags.Any(tag => !IsPosition(tag.X) || !IsPosition(tag.Y) || !FitsPhone(tag, onPhone)))
        {
            return Result.Failure<OpeningPicture>(Invalid);
        }

        return new OpeningPicture(imageId, phoneImageId, [.. tags]);
    }

    private static bool IsPosition(decimal? value) => value is >= 0 and <= MaxPosition;

    private static bool FitsPhone(PriceTag tag, bool onPhone)
    {
        return onPhone
            ? IsPosition(tag.PhoneX) && IsPosition(tag.PhoneY)
            : tag.PhoneX is null && tag.PhoneY is null;
    }
}
