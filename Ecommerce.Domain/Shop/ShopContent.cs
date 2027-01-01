using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Shop;

// What the shop says about itself. There is one: its row comes with the database, and an admin edits it.
public sealed class ShopContent : AggregateRoot<ShopContentId>
{
    private ShopContent(ShopContentId id, ShopName name, ShopHeadline headline, ShopFooterText footerText, ShopPage aboutPage, ShopPage deliveryPage, ShopPage returnsPage, uint version, DateTime createdOnUtc) : base(id)
    {
        Version = version;
        Name = name;
        Headline = headline;
        FooterText = footerText;
        AboutPage = aboutPage;
        DeliveryPage = deliveryPage;
        ReturnsPage = returnsPage;
        CreatedOnUtc = createdOnUtc;
    }

    public ShopName Name { get; private set; }
    public ShopHeadline Headline { get; private set; }
    public ShopFooterText FooterText { get; private set; }
    public ShopPage AboutPage { get; private set; }
    public ShopPage DeliveryPage { get; private set; }
    public ShopPage ReturnsPage { get; private set; }

    // The opening picture: all three are empty when there is none. OpeningPicture holds their rules.
    public ShopImageId? OpeningImageId { get; private set; }
    public ShopImageId? OpeningPhoneImageId { get; private set; }
    public IReadOnlyList<PriceTag> OpeningTags { get; private set; } = [];

    // Set by the database, and different after every save.
    public uint Version { get; private set; }

    public DateTime CreatedOnUtc { get; private set; }
    public DateTime? UpdatedOnUtc { get; private set; }

    public static ShopContent Create(ShopName name, ShopHeadline headline, ShopFooterText footerText, ShopPage aboutPage, ShopPage deliveryPage, ShopPage returnsPage, DateTime createdOnUtc)
    {
        return new ShopContent(ShopContentId.Only, name, headline, footerText, aboutPage, deliveryPage, returnsPage, version: 0, createdOnUtc);
    }

    public bool IsChangedSince(uint expectedVersion) => Version != expectedVersion;

    // expectedVersion is the version the caller saw. When the content was saved since, nothing changes.
    public static Result Update(ShopContent content, ShopName name, ShopHeadline headline, ShopFooterText footerText, ShopPage aboutPage, ShopPage deliveryPage, ShopPage returnsPage, OpeningPicture? openingPicture, uint expectedVersion, DateTime updatedOnUtc)
    {
        if (content.IsChangedSince(expectedVersion))
        {
            return Result.Failure(ShopContentErrors.Changed);
        }

        content.Name = name;
        content.Headline = headline;
        content.FooterText = footerText;
        content.AboutPage = aboutPage;
        content.DeliveryPage = deliveryPage;
        content.ReturnsPage = returnsPage;
        content.OpeningImageId = openingPicture?.ImageId;
        content.OpeningPhoneImageId = openingPicture?.PhoneImageId;
        content.OpeningTags = openingPicture?.Tags ?? [];
        content.UpdatedOnUtc = updatedOnUtc;

        return Result.Success();
    }
}
