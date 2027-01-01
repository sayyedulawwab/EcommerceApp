using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.UnitTests.Products;

public class ProductImageTests
{
    private static readonly ProductId Product = ProductId.New();

    [Fact]
    public void Create_Should_PutItFirst_WhenTheProductHasNoPictures()
    {
        Result<ProductImage> result = Create([]);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.Position);
        Assert.Equal($"products/{Product.Value}/{result.Value.Id.Value}", result.Value.StorageKey);
    }

    [Fact]
    public void Create_Should_LeaveTheGapAndPutItLast_WhenTheLastPlaceIsFree()
    {
        List<ProductImage> images = CreateMany(3);
        images.RemoveAt(1);

        ProductImage added = Create(images).Value;

        Assert.Equal(4, added.Position);
        Assert.Equal([1, 3], images.Select(image => image.Position));
    }

    [Fact]
    public void Create_Should_CloseTheGaps_WhenTheLastPlaceIsTakenAndOthersAreFree()
    {
        List<ProductImage> images = CreateMany(5);
        images.RemoveAt(3);
        images.RemoveAt(0);

        ProductImage added = Create(images).Value;

        Assert.Equal([1, 2, 3], images.Select(image => image.Position));
        Assert.Equal(4, added.Position);
    }

    [Fact]
    public void Create_Should_Fail_WhenTheProductHasFivePictures()
    {
        Result<ProductImage> result = Create(CreateMany(5));

        Assert.Equal(ProductImageErrors.LimitReached, result.Error);
    }

    [Theory]
    [InlineData(ProductImage.MaxSizeInBytes, true)]
    [InlineData(ProductImage.MaxSizeInBytes + 1, false)]
    public void Create_Should_AcceptAtMostFiveMegabytes(long size, bool accepted)
    {
        Result<ProductImage> result = ProductImage.Create(Product, ImageType.Png, size, [], DateTime.UtcNow);

        Assert.Equal(accepted, result.IsSuccess);
        Assert.Equal(accepted ? Error.None : ProductImageErrors.TooLarge, result.Error);
    }

    private static Result<ProductImage> Create(IReadOnlyCollection<ProductImage> existing)
    {
        return ProductImage.Create(Product, ImageType.Png, 100, existing, DateTime.UtcNow);
    }

    private static List<ProductImage> CreateMany(int count)
    {
        List<ProductImage> images = [];

        for (int i = 0; i < count; i++)
        {
            images.Add(Create(images).Value);
        }

        return images;
    }
}
