using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products.Events;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.Products;

public sealed class Product : AggregateRoot<ProductId>
{
    public const int MaxSpecifications = 20;

    private Product(ProductId id, ProductName name, ProductDescription description, ProductPrices prices, IReadOnlyList<ProductSpecification> specifications, int quantity, CategoryId categoryId, DateTime createdOnUtc) : base(id)
    {
        Name = name;
        Description = description;
        SetPrices(prices);
        Specifications = [.. specifications];
        Quantity = quantity;
        CategoryId = categoryId;
        CreatedOnUtc = createdOnUtc;
    }

    #pragma warning disable CS8618 // Used by EF Core to materialize the entity
    private Product()
    {
    }
    #pragma warning restore CS8618

    public CategoryId CategoryId { get; private set; }
    public ProductName Name { get; private set; }
    public ProductDescription Description { get; private set; }
    // Null when neither price is stored: the previous release can still add such a product while this one is deployed.
    public ProductPrices? Prices { get; private set; }
    // The single price the previous release reads. Every write fills both; this release reads Prices instead.
    // Nullable because a later release stops writing them, and a rollback from it must still load those rows.
    public decimal? PriceAmount { get; private set; }
    public Currency? PriceCurrency { get; private set; }
    // In the order they were given, which is the order they are shown in.
    public IReadOnlyList<ProductSpecification> Specifications { get; private set; }
    public int Quantity { get; private set; }
    public DateTime CreatedOnUtc { get; private set; }
    public DateTime? UpdatedOnUtc { get; private set; }

    public static Result<Product> Create(ProductName name, ProductDescription description, ProductPrices prices, IReadOnlyList<ProductSpecification> specifications, int quantity, CategoryId categoryId, DateTime createdOnUtc)
    {
        Result valid = Validate(specifications, quantity);

        if (valid.IsFailure)
        {
            return Result.Failure<Product>(valid.Error);
        }

        var product = new Product(ProductId.New(), name, description, prices, specifications, quantity, categoryId, createdOnUtc);

        product.RecordDomainEvent(new ProductCreatedDomainEvent(product.Id));

        return product;
    }

    // expectedQuantity is the stock the caller saw when it chose the new quantity. Orders change the stock, so
    // setting it from an older number would offer sold items again.
    public static Result Update(Product product, ProductName name, ProductDescription description, ProductPrices prices, IReadOnlyList<ProductSpecification> specifications, int quantity, int expectedQuantity, CategoryId categoryId, DateTime updatedOnUtc)
    {
        Result valid = Validate(specifications, quantity);

        if (valid.IsFailure)
        {
            return valid;
        }

        if (product.Quantity != expectedQuantity)
        {
            return Result.Failure(ProductErrors.StockChanged);
        }

        product.Name = name;
        product.Description = description;
        product.SetPrices(prices);
        product.Specifications = [.. specifications];
        product.Quantity = quantity;
        product.CategoryId = categoryId;
        product.UpdatedOnUtc = updatedOnUtc;

        return Result.Success();
    }

    private void SetPrices(ProductPrices prices)
    {
        Money preferred = prices.PreferredPrice();

        Prices = prices;
        PriceAmount = preferred.Amount;
        PriceCurrency = preferred.Currency;
    }

    private static Result Validate(IReadOnlyList<ProductSpecification> specifications, int quantity)
    {
        if (specifications.Count > MaxSpecifications)
        {
            return Result.Failure(ProductErrors.TooManySpecifications);
        }

        if (specifications.DistinctBy(specification => specification.Name, StringComparer.OrdinalIgnoreCase).Count() != specifications.Count)
        {
            return Result.Failure(ProductErrors.DuplicateSpecification);
        }

        if (quantity < 0)
        {
            return Result.Failure(ProductErrors.InvalidQuantity);
        }

        return Result.Success();
    }

    public Result RemoveStock(int quantity, DateTime updatedOnUtc)
    {
        // A negative quantity would add stock instead of removing it.
        if (quantity <= 0)
        {
            return Result.Failure(ProductErrors.InvalidStockQuantity);
        }

        if (quantity > Quantity)
        {
            return Result.Failure(ProductErrors.InsufficientStock);
        }

        Quantity -= quantity;
        UpdatedOnUtc = updatedOnUtc;

        return Result.Success();
    }

    // Gives stock back, for example when an order is cancelled.
    public Result AddStock(int quantity, DateTime updatedOnUtc)
    {
        if (quantity <= 0)
        {
            return Result.Failure(ProductErrors.InvalidStockQuantity);
        }

        Quantity += quantity;
        UpdatedOnUtc = updatedOnUtc;

        return Result.Success();
    }
}
