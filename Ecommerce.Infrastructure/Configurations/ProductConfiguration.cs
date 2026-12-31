using System.Text.Json;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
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

        // One jsonb column: [{"name": "...", "value": "..."}], in the order given. The database default is for the
        // previous release, which inserts products without naming this column.
        builder.Property(product => product.Specifications)
               .HasColumnType("jsonb")
               .HasDefaultValueSql("'[]'::jsonb")
               .HasConversion(
                   specifications => ToJson(specifications),
                   json => FromJson(json),
                   // Compares the items, not the list's reference, so EF Core also saves a change made inside the list.
                   // The third function copies the list: the copy is what a later save compares against.
                   new ValueComparer<IReadOnlyList<ProductSpecification>>(
                       (left, right) => left!.SequenceEqual(right!),
                       specifications => specifications.Aggregate(0, (hash, specification) => HashCode.Combine(hash, specification)),
                       specifications => specifications.ToList()));

        // For containment searches (specifications @> '[...]'). jsonb_path_ops supports only those, and is smaller.
        builder.HasIndex(product => product.Specifications)
               .HasMethod("gin")
               .HasOperators("jsonb_path_ops");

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

    // Web defaults write the property names in lower case: "name" and "value". The product search builds its
    // containment filters with this too, so they always have the stored shape.
    internal static string ToJson(IReadOnlyList<ProductSpecification> specifications) =>
        JsonSerializer.Serialize(specifications.Select(specification => new StoredSpecification(specification.Name, specification.Value)), JsonSerializerOptions.Web);

    private static List<ProductSpecification> FromJson(string json) =>
        [.. JsonSerializer.Deserialize<List<StoredSpecification>>(json, JsonSerializerOptions.Web)!
            .Select(stored => ProductSpecification.Create(stored.Name, stored.Value).Value)];

    // The domain type has no public constructor, so it is read back through its Create method.
    private sealed record StoredSpecification(string Name, string Value);
}
