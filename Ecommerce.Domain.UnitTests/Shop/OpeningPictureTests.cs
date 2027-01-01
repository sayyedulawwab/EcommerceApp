using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Shop;

namespace Ecommerce.Domain.UnitTests.Shop;

public class OpeningPictureTests
{
    private static readonly ShopImageId ImageId = ShopImageId.New();

    private static readonly ShopImageId PhoneImageId = ShopImageId.New();

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void Create_Should_Succeed_WithFiveTagsAtTheEdges(int position)
    {
        List<PriceTag> tags = [.. Enumerable.Range(0, 5).Select(_ => Tag(position, position, null, null))];

        Result<OpeningPicture> result = OpeningPicture.Create(ImageId, null, tags);

        Assert.True(result.IsSuccess);
        Assert.Equal(tags, result.Value.Tags);
    }

    [Fact]
    public void Create_Should_Succeed_WithPhonePositions_WhenThereIsAPhonePicture()
    {
        Assert.True(OpeningPicture.Create(ImageId, PhoneImageId, [Tag(1, 2, 3, 4)]).IsSuccess);
    }

    [Fact]
    public void Create_Should_Fail_WithSixTags()
    {
        List<PriceTag> tags = [.. Enumerable.Range(0, 6).Select(_ => Tag(1, 1, null, null))];

        Assert.Equal(OpeningPicture.Invalid, OpeningPicture.Create(ImageId, null, tags).Error);
    }

    [Fact]
    public void Create_Should_Fail_WhenAProductIsTaggedTwice()
    {
        PriceTag tag = Tag(1, 1, null, null);

        Assert.Equal(OpeningPicture.Invalid, OpeningPicture.Create(ImageId, null, [tag, tag with { X = 50 }]).Error);
    }

    [Theory]
    [InlineData(false, -1, 1, null, null)]
    [InlineData(false, 101, 1, null, null)]
    [InlineData(false, 1, -1, null, null)]
    [InlineData(false, 1, 101, null, null)]
    [InlineData(false, 1, 1, 1, null)]
    [InlineData(false, 1, 1, null, 1)]
    [InlineData(true, 1, 1, null, 1)]
    [InlineData(true, 1, 1, 1, null)]
    [InlineData(true, 1, 1, 101, 1)]
    [InlineData(true, 1, 1, 1, -1)]
    public void Create_Should_Fail_WhenAPositionDoesNotFit(bool onPhone, int x, int y, int? phoneX, int? phoneY)
    {
        Result<OpeningPicture> result = OpeningPicture.Create(ImageId, onPhone ? PhoneImageId : null, [Tag(x, y, phoneX, phoneY)]);

        Assert.Equal(OpeningPicture.Invalid, result.Error);
    }

    [Fact]
    public void CreateShopImage_Should_AcceptAFileAtTheLimit_AndRefuseOneByteMore()
    {
        Result<ShopImage> atTheLimit = ShopImage.Create(ImageType.Png, 5 * 1024 * 1024, DateTime.UtcNow);

        Assert.Equal($"shop/{atTheLimit.Value.Id.Value}", atTheLimit.Value.StorageKey);
        Assert.Equal(ShopImageErrors.TooLarge, ShopImage.Create(ImageType.Png, (5 * 1024 * 1024) + 1, DateTime.UtcNow).Error);
    }

    private static PriceTag Tag(decimal x, decimal y, decimal? phoneX, decimal? phoneY)
    {
        return new PriceTag(ProductId.New(), x, y, phoneX, phoneY);
    }
}
