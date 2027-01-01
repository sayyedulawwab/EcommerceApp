using Ecommerce.Application.Shop.AddShopImage;
using Ecommerce.Application.Shop.EditShopContent;
using FluentValidation.Results;

namespace Ecommerce.Application.UnitTests.Shop;

public class OpeningPictureValidatorTests
{
    private static readonly EditShopContentCommandValidator Validator = new();

    private static readonly OpeningPictureItem Wide = new(Guid.CreateVersion7(), null, [Tag()]);

    private static readonly OpeningPictureItem WithPhone = new(Guid.CreateVersion7(), Guid.CreateVersion7(), [Tag() with { PhoneX = 0, PhoneY = 100 }]);

    [Fact]
    public void Validate_Should_Succeed_WithoutAPicture_WithOne_AndWithFiveTags()
    {
        Assert.True(Validate(null).IsValid);
        Assert.True(Validate(Wide with { Tags = [] }).IsValid);
        Assert.True(Validate(WithPhone).IsValid);
        Assert.True(Validate(Wide with { Tags = [.. Enumerable.Range(0, 5).Select(_ => Tag())] }).IsValid);
    }

    [Fact]
    public void Validate_Should_Fail_WithSixTags()
    {
        // Each has a bad position too, which isn't worth an error of its own in a list that is too long.
        ValidationResult result = Validate(Wide with { Tags = [.. Enumerable.Range(0, 6).Select(_ => Tag() with { X = -1 })] });

        ValidationAssert.HasSingleError(result, "OpeningPicture.Tags");
    }

    [Fact]
    public void Validate_Should_Fail_WhenAProductIsTaggedTwice()
    {
        PriceTagItem tag = Tag();

        ValidationAssert.HasSingleError(Validate(Wide with { Tags = [tag, tag with { X = 90 }] }), "OpeningPicture.Tags");
    }

    [Fact]
    public void Validate_Should_Fail_WhenTheTagsAreNullOrHoldNull()
    {
        ValidationAssert.HasSingleError(Validate(Wide with { Tags = null! }), "OpeningPicture.Tags");
        ValidationAssert.HasSingleError(Validate(Wide with { Tags = [null!] }), "OpeningPicture.Tags[0]");
    }

    [Fact]
    public void Validate_Should_Fail_WhenAnIdIsEmpty()
    {
        ValidationAssert.HasSingleError(Validate(Wide with { ImageId = Guid.Empty }), "OpeningPicture.ImageId");
        ValidationAssert.HasSingleError(Validate(WithPhone with { PhoneImageId = Guid.Empty }), "OpeningPicture.PhoneImageId");
        ValidationAssert.HasSingleError(Validate(Wide with { Tags = [Tag() with { ProductId = Guid.Empty }] }), "OpeningPicture.Tags[0].ProductId");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Validate_Should_Fail_WhenAPositionIsOutside0To100(int position)
    {
        PriceTagItem onPhone = WithPhone.Tags[0];

        ValidationAssert.HasSingleError(Validate(Wide with { Tags = [Tag() with { X = position }] }), "OpeningPicture.Tags[0].X");
        ValidationAssert.HasSingleError(Validate(Wide with { Tags = [Tag() with { Y = position }] }), "OpeningPicture.Tags[0].Y");
        ValidationAssert.HasSingleError(Validate(WithPhone with { Tags = [onPhone with { PhoneX = position }] }), "OpeningPicture.Tags[0].PhoneX");
        ValidationAssert.HasSingleError(Validate(WithPhone with { Tags = [onPhone with { PhoneY = position }] }), "OpeningPicture.Tags[0].PhoneY");
    }

    [Fact]
    public void Validate_Should_RequirePhonePositions_ExactlyWhenThereIsAPhonePicture()
    {
        PriceTagItem onPhone = WithPhone.Tags[0];

        ValidationAssert.HasSingleError(Validate(WithPhone with { Tags = [onPhone with { PhoneX = null }] }), "OpeningPicture.Tags[0].PhoneX");
        ValidationAssert.HasSingleError(Validate(WithPhone with { Tags = [onPhone with { PhoneY = null }] }), "OpeningPicture.Tags[0].PhoneY");
        ValidationAssert.HasSingleError(Validate(Wide with { Tags = [Tag() with { PhoneX = 1 }] }), "OpeningPicture.Tags[0].PhoneX");
        ValidationAssert.HasSingleError(Validate(Wide with { Tags = [Tag() with { PhoneY = 1 }] }), "OpeningPicture.Tags[0].PhoneY");
    }

    [Fact]
    public void ValidateUpload_Should_Fail_WhenTheFileIsEmptyOrNotAPicture()
    {
        var validator = new AddShopImageCommandValidator();
        using var empty = new MemoryStream();
        using var text = new MemoryStream("<svg/>"u8.ToArray());

        ValidationAssert.HasSingleError(validator.Validate(new AddShopImageCommand(empty)), "File");
        ValidationAssert.HasSingleError(validator.Validate(new AddShopImageCommand(text)), "File");
    }

    private static ValidationResult Validate(OpeningPictureItem? picture)
    {
        return Validator.Validate(new EditShopContentCommand("Name", "Headline", "", "", "", "", 1, picture));
    }

    private static PriceTagItem Tag()
    {
        return new PriceTagItem(Guid.CreateVersion7(), 10, 20, null, null);
    }
}
