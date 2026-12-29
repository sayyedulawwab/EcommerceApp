using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ecommerce.Infrastructure.Configurations;
internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");

        builder.HasKey(product => product.Id);

        builder.Property(product => product.Id)
               .HasConversion(productId => productId.Value, value => new ProductId(value));

        builder.Property(product => product.Name)
               .HasMaxLength(ProductName.MaxLength)
               .HasConversion(name => name.Value, value => ProductName.Create(value).Value);

        // Lets the keyword search (ILIKE '%...%') use an index instead of reading every row.
        builder.HasIndex(product => product.Name)
               .HasMethod("gin")
               .HasOperators("gin_trgm_ops");

        builder.Property(product => product.Description)
               .HasMaxLength(ProductDescription.MaxLength)
               .HasConversion(description => description.Value, value => ProductDescription.Create(value).Value);

        builder.Property(product => product.Quantity);

        // PostgreSQL's xmin system column changes on every update, so two orders that both read the same stock can't both save.
        builder.Property<uint>("Version")
               .HasColumnName("xmin")
               .HasColumnType("xid")
               .IsRowVersion();

        // Both columns are optional, so EF Core leaves Prices null for a row that has neither.
        builder.OwnsOne(product => product.Prices, pricesBuilder =>
        {
            pricesBuilder.Property(prices => prices.Bdt)
                         .HasColumnName("price_bdt")
                         .HasColumnType("decimal(18, 2)");

            pricesBuilder.Property(prices => prices.Usd)
                         .HasColumnName("price_usd")
                         .HasColumnType("decimal(18, 2)");
        });

        // The single price the previous release reads. Plain nullable properties, not an owned Money,
        // so a row loads whichever of the two columns is null.
        builder.Property(product => product.PriceAmount)
               .HasColumnType("decimal(18, 2)");

        builder.Property(product => product.PriceCurrency)
               .HasConversion(currency => currency!.Code, code => Currency.FromCode(code).Value)
               .HasDefaultValue(Currency.Bdt);

        builder.Property(product => product.CreatedOnUtc);
        builder.Property(product => product.UpdatedOnUtc);

        // Restrict, not cascade: deleting a category must not delete its products.
        builder.HasOne<Category>()
               .WithMany()
               .HasForeignKey(product => product.CategoryId)
               .OnDelete(DeleteBehavior.Restrict);

    }
}
