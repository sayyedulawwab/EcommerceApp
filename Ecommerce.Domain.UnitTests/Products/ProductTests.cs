using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.UnitTests.Products;

public class ProductTests
{
    private static readonly DateTime UtcNow = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void RemoveStock_Should_RemoveQuantity_WhenStockIsEnough()
    {
        Product product = CreateProduct(quantity: 10);

        Result result = product.RemoveStock(4, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(6, product.Quantity);
        Assert.Equal(UtcNow, product.UpdatedOnUtc);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void RemoveStock_Should_ReturnInvalidStockQuantity_WhenQuantityIsNotPositive(int quantity)
    {
        Product product = CreateProduct(quantity: 10);

        Result result = product.RemoveStock(quantity, UtcNow);

        Assert.True(result.IsFailure);
        Assert.Equal(ProductErrors.InvalidStockQuantity, result.Error);
        Assert.Equal(10, product.Quantity);
    }

    [Fact]
    public void Update_Should_WriteTheOldPriceColumns_WhenThePricesChange()
    {
        Product product = CreateProduct(quantity: 10);

        Product.Update(product, product.Name, product.Description, ProductPrices.Create(1500m, 20m).Value, [], 10, 10, product.CategoryId, UtcNow);

        Assert.Equal(1500m, product.PriceAmount);
        Assert.Equal(Currency.Bdt, product.PriceCurrency);

        Product.Update(product, product.Name, product.Description, ProductPrices.Create(null, 20m).Value, [], 10, 10, product.CategoryId, UtcNow);

        Assert.Equal(20m, product.PriceAmount);
        Assert.Equal(Currency.Usd, product.PriceCurrency);
    }

    [Fact]
    public void Create_Should_ReturnInvalidQuantity_WhenQuantityIsNegative()
    {
        Result<Product> result = Product.Create(
            ProductName.Create("Keyboard").Value,
            ProductDescription.Create("Mechanical keyboard").Value,
            ProductPrices.Create(null, 100m).Value,
            [],
            -1,
            CategoryId.New(),
            UtcNow);

        Assert.True(result.IsFailure);
        Assert.Equal(ProductErrors.InvalidQuantity, result.Error);
    }

    [Fact]
    public void Update_Should_LeaveProductUnchanged_WhenQuantityIsNegative()
    {
        Product product = CreateProduct(quantity: 10);

        Result result = Product.Update(
            product,
            ProductName.Create("Other").Value,
            product.Description,
            ProductPrices.Create(1500m, null).Value,
            [],
            -1,
            10,
            product.CategoryId,
            UtcNow);

        Assert.True(result.IsFailure);
        Assert.Equal(ProductErrors.InvalidQuantity, result.Error);
        Assert.Equal("Keyboard", product.Name.Value);
        Assert.Equal(10, product.Quantity);
    }

    [Fact]
    public void Update_Should_SetTheNewStock_WhenTheExpectedStockIsTheCurrentOne()
    {
        Product product = CreateProduct(quantity: 10);
        product.RemoveStock(2, UtcNow);

        Result result = Product.Update(product, product.Name, product.Description, ProductPrices.Create(null, 20m).Value, [], 25, 8, product.CategoryId, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(25, product.Quantity);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(7)]
    public void Update_Should_ReturnStockChangedAndLeaveProductUnchanged_WhenTheExpectedStockIsNotTheCurrentOne(int expectedQuantity)
    {
        Product product = CreateProduct(quantity: 10);
        product.RemoveStock(2, UtcNow);

        Result result = Product.Update(product, ProductName.Create("Other").Value, product.Description, ProductPrices.Create(1500m, null).Value, [], 25, expectedQuantity, product.CategoryId, UtcNow.AddDays(1));

        Assert.Equal(ProductErrors.StockChanged, result.Error);
        Assert.Equal("Keyboard", product.Name.Value);
        Assert.Equal(100m, product.Prices?.Usd);
        Assert.Equal(8, product.Quantity);
        Assert.Equal(UtcNow, product.UpdatedOnUtc);
    }

    private static Product CreateProduct(int quantity)
    {
        return Product.Create(
            ProductName.Create("Keyboard").Value,
            ProductDescription.Create("Mechanical keyboard").Value,
            ProductPrices.Create(null, 100m).Value,
            [],
            quantity,
            CategoryId.New(),
            UtcNow).Value;
    }

    [Fact]
    public void Create_Should_KeepTheSpecificationsInOrder_WhenThereAreTwenty()
    {
        List<ProductSpecification> specifications = Specifications(20);

        Result<Product> result = CreateWith(specifications);

        Assert.True(result.IsSuccess);
        Assert.Equal(specifications, result.Value.Specifications);
    }

    [Fact]
    public void Create_Should_ReturnTooManySpecifications_WhenThereAreTwentyOne()
    {
        Result<Product> result = CreateWith(Specifications(21));

        Assert.Equal(ProductErrors.TooManySpecifications, result.Error);
    }

    [Fact]
    public void Create_Should_ReturnDuplicateSpecification_WhenTwoNamesDifferOnlyInCase()
    {
        Result<Product> result = CreateWith(
        [
            ProductSpecification.Create("Colour", "Red").Value,
            ProductSpecification.Create(" colour ", "Blue").Value
        ]);

        Assert.Equal(ProductErrors.DuplicateSpecification, result.Error);
    }

    [Fact]
    public void Update_Should_LeaveProductUnchanged_WhenTwoSpecificationNamesAreTheSame()
    {
        Product product = CreateProduct(quantity: 10);
        ProductSpecification colour = ProductSpecification.Create("Colour", "Red").Value;

        Result result = Product.Update(product, ProductName.Create("Other").Value, product.Description, ProductPrices.Create(null, 20m).Value, [colour, colour], 10, 10, product.CategoryId, UtcNow);

        Assert.Equal(ProductErrors.DuplicateSpecification, result.Error);
        Assert.Equal("Keyboard", product.Name.Value);
        Assert.Empty(product.Specifications);
    }

    private static List<ProductSpecification> Specifications(int count)
    {
        return [.. Enumerable.Range(1, count).Select(number => ProductSpecification.Create($"Name {number}", "Value").Value)];
    }

    private static Result<Product> CreateWith(IReadOnlyList<ProductSpecification> specifications)
    {
        return Product.Create(
            ProductName.Create("Keyboard").Value,
            ProductDescription.Create("Mechanical keyboard").Value,
            ProductPrices.Create(null, 100m).Value,
            specifications,
            10,
            CategoryId.New(),
            UtcNow);
    }
}
