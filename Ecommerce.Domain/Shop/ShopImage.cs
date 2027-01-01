using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.Shop;

// A picture of the shop itself, not of a product. It is uploaded first, and the content then uses it by its ID.
public sealed class ShopImage : AggregateRoot<ShopImageId>
{
    private ShopImage(ShopImageId id, string storageKey, ImageType contentType, long sizeInBytes, DateTime createdOnUtc) : base(id)
    {
        StorageKey = storageKey;
        ContentType = contentType;
        SizeInBytes = sizeInBytes;
        CreatedOnUtc = createdOnUtc;
    }

    // Where the file is in file storage.
    public string StorageKey { get; private set; }
    public ImageType ContentType { get; private set; }
    public long SizeInBytes { get; private set; }
    public DateTime CreatedOnUtc { get; private set; }

    public static Result<ShopImage> Create(ImageType contentType, long sizeInBytes, DateTime createdOnUtc)
    {
        if (sizeInBytes > ImageType.MaxSizeInBytes)
        {
            return Result.Failure<ShopImage>(ShopImageErrors.TooLarge);
        }

        var id = ShopImageId.New();

        return new ShopImage(id, $"shop/{id.Value}", contentType, sizeInBytes, createdOnUtc);
    }
}
