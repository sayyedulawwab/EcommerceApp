using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shop;

namespace Ecommerce.Domain.UnitTests.Shop;

public class ShopContentTests
{
    private static readonly DateTime CreatedOnUtc = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime UpdatedOnUtc = new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_Should_UseTheOnlyId()
    {
        ShopContent content = CreateContent();

        Assert.Equal(ShopContentId.Only, content.Id);
    }

    [Fact]
    public void Update_Should_ChangeTheContent_WhenTheVersionMatches()
    {
        ShopContent content = CreateContent();

        Result result = Update(content, content.Version);

        Assert.True(result.IsSuccess);
        Assert.Equal("New name", content.Name.Value);
        Assert.Equal("New headline", content.Headline.Value);
        Assert.Equal("New footer", content.FooterText.Value);
        Assert.Equal("New about", content.AboutPage.Value);
        Assert.Equal("New delivery", content.DeliveryPage.Value);
        Assert.Equal("New returns", content.ReturnsPage.Value);
        Assert.Equal(UpdatedOnUtc, content.UpdatedOnUtc);
    }

    [Fact]
    public void Update_Should_ChangeNothing_WhenTheVersionDiffers()
    {
        ShopContent content = CreateContent();

        Result result = Update(content, content.Version + 1);

        Assert.Equal(ShopContentErrors.Changed, result.Error);
        Assert.Equal("Name", content.Name.Value);
        Assert.Equal("About", content.AboutPage.Value);
        Assert.Null(content.UpdatedOnUtc);
    }

    [Fact]
    public void Update_Should_SetAndThenRemoveTheOpeningPicture()
    {
        ShopContent content = CreateContent();
        var imageId = ShopImageId.New();
        var phoneImageId = ShopImageId.New();
        PriceTag tag = new(ProductId.New(), 10, 20, 30, 40);

        Update(content, content.Version, OpeningPicture.Create(imageId, phoneImageId, [tag]).Value);

        Assert.Equal(imageId, content.OpeningImageId);
        Assert.Equal(phoneImageId, content.OpeningPhoneImageId);
        Assert.Equal(tag, Assert.Single(content.OpeningTags));

        Update(content, content.Version);

        Assert.Null(content.OpeningImageId);
        Assert.Null(content.OpeningPhoneImageId);
        Assert.Empty(content.OpeningTags);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a\0b")]
    public void CreateNameAndHeadline_Should_Fail_WhenTheTextIsBlankOrHasNul(string value)
    {
        Assert.Equal(ShopName.Invalid, ShopName.Create(value).Error);
        Assert.Equal(ShopHeadline.Invalid, ShopHeadline.Create(value).Error);
    }

    [Fact]
    public void Create_Should_AcceptTextAtItsLimit_AndRefuseOneCharacterMore()
    {
        Assert.True(ShopName.Create(new string('a', 60)).IsSuccess);
        Assert.Equal(ShopName.Invalid, ShopName.Create(new string('a', 61)).Error);
        Assert.True(ShopHeadline.Create(new string('a', 120)).IsSuccess);
        Assert.Equal(ShopHeadline.Invalid, ShopHeadline.Create(new string('a', 121)).Error);
        Assert.True(ShopFooterText.Create(new string('a', 300)).IsSuccess);
        Assert.Equal(ShopFooterText.Invalid, ShopFooterText.Create(new string('a', 301)).Error);
        Assert.True(ShopPage.Create(new string('a', 10_000)).IsSuccess);
        Assert.Equal(ShopPage.Invalid, ShopPage.Create(new string('a', 10_001)).Error);
    }

    [Fact]
    public void CreateFooterTextAndPage_Should_KeepTheTextAsTyped_WhenItIsEmptyOrHasLineBreaks()
    {
        const string Markdown = "  # Title\r\n\r\n- <b>one</b>\n";

        Assert.Equal(string.Empty, ShopFooterText.Create(string.Empty).Value.Value);
        Assert.Equal(string.Empty, ShopPage.Create(string.Empty).Value.Value);
        Assert.Equal(Markdown, ShopPage.Create(Markdown).Value.Value);
    }

    [Fact]
    public void CreateFooterTextAndPage_Should_Fail_WhenTheTextHasNul()
    {
        Assert.Equal(ShopFooterText.Invalid, ShopFooterText.Create("a\0b").Error);
        Assert.Equal(ShopPage.Invalid, ShopPage.Create("a\0b").Error);
    }

    private static ShopContent CreateContent()
    {
        return ShopContent.Create(
            ShopName.Create("Name").Value,
            ShopHeadline.Create("Headline").Value,
            ShopFooterText.Create("Footer").Value,
            ShopPage.Create("About").Value,
            ShopPage.Create("Delivery").Value,
            ShopPage.Create("Returns").Value,
            CreatedOnUtc);
    }

    private static Result Update(ShopContent content, uint expectedVersion, OpeningPicture? openingPicture = null)
    {
        return ShopContent.Update(
            content,
            ShopName.Create("New name").Value,
            ShopHeadline.Create("New headline").Value,
            ShopFooterText.Create("New footer").Value,
            ShopPage.Create("New about").Value,
            ShopPage.Create("New delivery").Value,
            ShopPage.Create("New returns").Value,
            openingPicture,
            expectedVersion,
            UpdatedOnUtc);
    }
}
