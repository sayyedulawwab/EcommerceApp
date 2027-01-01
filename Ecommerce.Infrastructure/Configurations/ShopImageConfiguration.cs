using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Shop;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ecommerce.Infrastructure.Configurations;

internal sealed class ShopImageConfiguration : IEntityTypeConfiguration<ShopImage>
{
    public void Configure(EntityTypeBuilder<ShopImage> builder)
    {
        builder.ToTable("shop_images");

        builder.HasKey(image => image.Id);

        builder.Property(image => image.Id)
               .HasConversion(imageId => imageId.Value, value => new ShopImageId(value));

        builder.Property(image => image.StorageKey)
               .HasMaxLength(200);

        builder.Property(image => image.ContentType)
               .HasMaxLength(50)
               .HasConversion(type => type.ContentType, value => ImageType.FromContentType(value).Value);

        builder.Property(image => image.SizeInBytes);
        builder.Property(image => image.CreatedOnUtc);
    }
}
