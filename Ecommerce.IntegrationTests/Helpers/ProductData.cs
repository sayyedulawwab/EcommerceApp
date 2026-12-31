using Ecommerce.API.Controllers.Products;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.IntegrationTests.Helpers;

internal static class ProductData
{
    public static AddProductRequest Create(
        Guid? categoryId = null)
    {
        return new AddProductRequest
        {
            Name = "Mechanical Keyboard",
            Description = "RGB Mechanical Keyboard",
            PriceBdt = 11000m,
            PriceUsd = 99.99m,
            Quantity = 10,
            CategoryId = categoryId ?? Guid.NewGuid()
        };
    }

    public static Product CreateProduct(
        CategoryId categoryId,
        decimal priceAmount = 99.99m,
        string currencyCode = "USD",
        string name = "Mechanical Keyboard",
        IReadOnlyList<ProductSpecification>? specifications = null)
    {
        // A product priced in one currency only, so an order for it uses that currency.
        Currency currency = Currency.FromCode(currencyCode).Value;
        ProductPrices prices = ProductPrices.Create(
            currency == Currency.Bdt ? priceAmount : null,
            currency == Currency.Usd ? priceAmount : null).Value;

        return Product.Create(
            ProductName.Create(name).Value,
            ProductDescription.Create("RGB Mechanical Keyboard").Value,
            prices,
            specifications ?? [],
            10,
            categoryId,
            DateTime.UtcNow).Value;
    }

    public static Product CreateProductWithPrices(
        CategoryId categoryId,
        decimal? priceBdt,
        decimal? priceUsd,
        string name)
    {
        return Product.Create(
            ProductName.Create(name).Value,
            ProductDescription.Create("RGB Mechanical Keyboard").Value,
            ProductPrices.Create(priceBdt, priceUsd).Value,
            [],
            10,
            categoryId,
            DateTime.UtcNow).Value;
    }

    public static IReadOnlyList<ProductSpecification> Specifications(params (string Name, string Value)[] pairs)
    {
        return [.. pairs.Select(pair => ProductSpecification.Create(pair.Name, pair.Value).Value)];
    }

    // The methods below write rows this release never writes itself, so only SQL can make them.

    // An insert by the previous release, which doesn't know the specifications column.
    public static Task InsertWithoutSpecificationsAsync(ApplicationDbContext db, ProductId id, CategoryId categoryId)
    {
        return db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO products (id, name, description, price_amount, price_currency, price_usd, quantity, category_id, created_on_utc)
            VALUES ({id.Value}, 'Old keyboard', 'Added without specifications', 20, 'USD', 20, 1, {categoryId.Value}, now())
            """);
    }

    // A product the previous release added: the old columns are filled, the new ones are not.
    public static Task ClearNewPricesAsync(ApplicationDbContext db, ProductId id)
    {
        return db.Database.ExecuteSqlAsync($"UPDATE products SET price_bdt = NULL, price_usd = NULL WHERE id = {id.Value}");
    }

    // A product from a later release, which no longer writes the old columns.
    public static Task ClearOldPricesAsync(ApplicationDbContext db, ProductId id)
    {
        return db.Database.ExecuteSqlAsync($"UPDATE products SET price_amount = NULL, price_currency = NULL WHERE id = {id.Value}");
    }

    // The same, when the insert leaves the old columns out and price_currency gets its database default.
    public static Task ClearOldAmountAsync(ApplicationDbContext db, ProductId id)
    {
        return db.Database.ExecuteSqlAsync($"UPDATE products SET price_amount = NULL WHERE id = {id.Value}");
    }
}
