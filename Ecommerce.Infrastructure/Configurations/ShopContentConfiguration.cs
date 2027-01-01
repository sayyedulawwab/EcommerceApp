using Ecommerce.Domain.Shop;
using Microsoft.EntityFrameworkCore;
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

        // PostgreSQL's xmin system column changes on every update, so two saves that read the same content can't both succeed.
        builder.Property(content => content.Version)
               .HasColumnName("xmin")
               .HasColumnType("xid")
               .IsRowVersion();

        builder.Property(content => content.CreatedOnUtc);
        builder.Property(content => content.UpdatedOnUtc);
    }
}
