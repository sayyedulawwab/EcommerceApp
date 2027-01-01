using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ecommerce.Infrastructure.Configurations;

internal sealed class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    public void Configure(EntityTypeBuilder<ProductImage> builder)
    {
        builder.ToTable("product_images", table => table.HasCheckConstraint(
            "ck_product_images_position",
            $"position BETWEEN 1 AND {ProductImage.MaxPerProduct}"));

        builder.HasKey(image => image.Id);

        builder.Property(image => image.Id)
               .HasConversion(imageId => imageId.Value, value => new ProductImageId(value));

        builder.Property(image => image.StorageKey)
               .HasMaxLength(200);

        builder.Property(image => image.ContentType)
               .HasMaxLength(50)
               .HasConversion(type => type.ContentType, value => ImageType.FromContentType(value).Value);

        builder.Property(image => image.SizeInBytes);
        builder.Property(image => image.Position);
        builder.Property(image => image.CreatedOnUtc);

        // Two uploads at once can choose the same position: this index lets only one of them save.
        builder.HasIndex(image => new { image.ProductId, image.Position })
               .IsUnique();

        // A product's pictures are deleted with it.
        builder.HasOne<Product>()
               .WithMany()
               .HasForeignKey(image => image.ProductId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
