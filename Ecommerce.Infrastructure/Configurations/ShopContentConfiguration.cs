using System.Text.Json;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shop;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ecommerce.Infrastructure.Configurations;

internal sealed class ShopContentConfiguration : IEntityTypeConfiguration<ShopContent>
{
    public void Configure(EntityTypeBuilder<ShopContent> builder)
    {
        // The shop has one content: the key can't repeat, and no other key is allowed.
        builder.ToTable("shop_content", table => table.HasCheckConstraint(
            "ck_shop_content_one_row",
            $"id = '{ShopContentId.Only.Value}'"));

        builder.HasKey(content => content.Id);

        builder.Property(content => content.Id)
               .HasConversion(contentId => contentId.Value, value => new ShopContentId(value));

        builder.Property(content => content.Name)
               .HasMaxLength(ShopName.MaxLength)
               .HasConversion(name => name.Value, value => ShopName.Create(value).Value);

        builder.Property(content => content.Headline)
               .HasMaxLength(ShopHeadline.MaxLength)
               .HasConversion(headline => headline.Value, value => ShopHeadline.Create(value).Value);

        builder.Property(content => content.FooterText)
               .HasMaxLength(ShopFooterText.MaxLength)
               .HasConversion(text => text.Value, value => ShopFooterText.Create(value).Value);

        builder.Property(content => content.AboutPage)
               .HasMaxLength(ShopPage.MaxLength)
               .HasConversion(page => page.Value, value => ShopPage.Create(value).Value);

        builder.Property(content => content.DeliveryPage)
               .HasMaxLength(ShopPage.MaxLength)
               .HasConversion(page => page.Value, value => ShopPage.Create(value).Value);

        builder.Property(content => content.ReturnsPage)
               .HasMaxLength(ShopPage.MaxLength)
               .HasConversion(page => page.Value, value => ShopPage.Create(value).Value);

        builder.Property(content => content.OpeningImageId)
               .HasConversion(imageId => imageId!.Value, value => new ShopImageId(value));

        builder.Property(content => content.OpeningPhoneImageId)
               .HasConversion(imageId => imageId!.Value, value => new ShopImageId(value));

        // The two picture ids have no foreign key to shop_images. A save removes the rows it stops using in the same
        // SaveChanges as the content. With a foreign key, a save that had lost the race failed on that delete, and not
        // on the version. The version is what keeps the ids right: only a content save removes a picture, and it
        // changes the version, so a save that saw the picture before it went is refused.

        // One jsonb column. It has no foreign key to products: deleting a tagged product must not be refused.
        // The database default is for the row its migration adds.
        builder.Property(content => content.OpeningTags)
               .HasColumnType("jsonb")
               .HasDefaultValueSql("'[]'::jsonb")
               .HasConversion(
                   tags => ToJson(tags),
                   json => FromJson(json),
                   // Compares the items, not the list's reference. The third function copies the list.
                   new ValueComparer<IReadOnlyList<PriceTag>>(
                       (left, right) => left!.SequenceEqual(right!),
                       tags => tags.Aggregate(0, (hash, tag) => HashCode.Combine(hash, tag)),
                       tags => tags.ToList()));

        // PostgreSQL's xmin system column changes on every update, so two saves that read the same content can't both succeed.
        builder.Property(content => content.Version)
               .HasColumnName("xmin")
               .HasColumnType("xid")
               .IsRowVersion();

        builder.Property(content => content.CreatedOnUtc);
        builder.Property(content => content.UpdatedOnUtc);
    }

    // Web defaults write the property names in camel case: "productId", "x", "phoneX".
    private static string ToJson(IReadOnlyList<PriceTag> tags) =>
        JsonSerializer.Serialize(tags.Select(tag => new StoredTag(tag.ProductId.Value, tag.X, tag.Y, tag.PhoneX, tag.PhoneY)), JsonSerializerOptions.Web);

    private static List<PriceTag> FromJson(string json) =>
        [.. JsonSerializer.Deserialize<List<StoredTag>>(json, JsonSerializerOptions.Web)!
            .Select(stored => new PriceTag(new ProductId(stored.ProductId), stored.X, stored.Y, stored.PhoneX, stored.PhoneY))];

    private sealed record StoredTag(Guid ProductId, decimal X, decimal Y, decimal? PhoneX, decimal? PhoneY);
}
