using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.Products;

// One picture of a product. It refers to the product by ID and is saved on its own, so adding or removing
// a picture leaves the product's row, and with it the product's concurrency token, unchanged.
public sealed class ProductImage : AggregateRoot<ProductImageId>
{
    public const int MaxPerProduct = 5;

    public const int MaxSizeInBytes = ImageType.MaxSizeInBytes;

    private ProductImage(ProductImageId id, ProductId productId, string storageKey, ImageType contentType, long sizeInBytes, int position, DateTime createdOnUtc) : base(id)
    {
        ProductId = productId;
        StorageKey = storageKey;
        ContentType = contentType;
        SizeInBytes = sizeInBytes;
        Position = position;
        CreatedOnUtc = createdOnUtc;
    }

    public ProductId ProductId { get; private set; }
    // Where the file is in file storage.
    public string StorageKey { get; private set; }
    public ImageType ContentType { get; private set; }
    public long SizeInBytes { get; private set; }
    // 1 to 5, in upload order. The lowest is the main picture. Deleting a picture leaves a gap.
    public int Position { get; private set; }
    public DateTime CreatedOnUtc { get; private set; }

    // A new picture always comes last. existing holds all pictures the product has now: when the last position
    // is taken but a picture was deleted before it, they are moved up to close the gaps.
    public static Result<ProductImage> Create(ProductId productId, ImageType contentType, long sizeInBytes, IReadOnlyCollection<ProductImage> existing, DateTime createdOnUtc)
    {
        if (sizeInBytes > MaxSizeInBytes)
        {
            return Result.Failure<ProductImage>(ProductImageErrors.TooLarge);
        }

        if (existing.Count >= MaxPerProduct)
        {
            return Result.Failure<ProductImage>(ProductImageErrors.LimitReached);
        }

        int lastPosition = existing.Count == 0 ? 0 : existing.Max(image => image.Position);

        if (lastPosition == MaxPerProduct)
        {
            lastPosition = 0;

            foreach (ProductImage image in existing.OrderBy(image => image.Position))
            {
                image.Position = ++lastPosition;
            }
        }

        var id = ProductImageId.New();

        return new ProductImage(id, productId, $"products/{productId.Value}/{id.Value}", contentType, sizeInBytes, lastPosition + 1, createdOnUtc);
    }
}
