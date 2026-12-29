using Ecommerce.Application.Products.AddProduct;
using Ecommerce.Application.Products.EditProduct;
using FluentValidation.Results;

namespace Ecommerce.Application.UnitTests.Products;

public class ProductCommandValidatorTests
{
    private static readonly AddProductCommandValidator AddValidator = new();
    private static readonly EditProductCommandValidator EditValidator = new();
    private static readonly AddProductCommand ValidAddCommand = new("Keyboard", "Mechanical keyboard", 5500m, 49.99m, 10, Guid.CreateVersion7());
    private static readonly EditProductCommand ValidEditCommand = new(Guid.CreateVersion7(), "Keyboard", "Mechanical keyboard", 5500m, 49.99m, 10, Guid.CreateVersion7());

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenCommandsAreValid()
    {
        Assert.True(AddValidator.Validate(ValidAddCommand).IsValid);
        Assert.True(EditValidator.Validate(ValidEditCommand).IsValid);
    }

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenQuantityIsZero()
    {
        Assert.True(AddValidator.Validate(ValidAddCommand with { Quantity = 0 }).IsValid);
        Assert.True(EditValidator.Validate(ValidEditCommand with { Quantity = 0 }).IsValid);
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenNameIsEmpty()
    {
        ValidationAssert.HasSingleError(AddValidator.Validate(ValidAddCommand with { Name = "" }), nameof(AddProductCommand.Name));
        ValidationAssert.HasSingleError(EditValidator.Validate(ValidEditCommand with { Name = "" }), nameof(EditProductCommand.Name));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenNameIsLongerThan200Characters()
    {
        string name = new('a', 201);

        ValidationAssert.HasSingleError(AddValidator.Validate(ValidAddCommand with { Name = name }), nameof(AddProductCommand.Name));
        ValidationAssert.HasSingleError(EditValidator.Validate(ValidEditCommand with { Name = name }), nameof(EditProductCommand.Name));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenDescriptionIsLongerThan2000Characters()
    {
        string description = new('a', 2001);

        ValidationAssert.HasSingleError(AddValidator.Validate(ValidAddCommand with { Description = description }), nameof(AddProductCommand.Description));
        ValidationAssert.HasSingleError(EditValidator.Validate(ValidEditCommand with { Description = description }), nameof(EditProductCommand.Description));
    }

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenOnlyOnePriceIsSet()
    {
        Assert.True(AddValidator.Validate(ValidAddCommand with { PriceBdt = null }).IsValid);
        Assert.True(AddValidator.Validate(ValidAddCommand with { PriceUsd = null }).IsValid);
        Assert.True(EditValidator.Validate(ValidEditCommand with { PriceBdt = null }).IsValid);
        Assert.True(EditValidator.Validate(ValidEditCommand with { PriceUsd = null }).IsValid);
    }

    [Fact]
    public void Validate_Should_ReturnOneError_WhenBothPricesAreNull()
    {
        ValidationAssert.HasSingleError(AddValidator.Validate(ValidAddCommand with { PriceBdt = null, PriceUsd = null }), nameof(AddProductCommand.PriceBdt));
        ValidationAssert.HasSingleError(EditValidator.Validate(ValidEditCommand with { PriceBdt = null, PriceUsd = null }), nameof(EditProductCommand.PriceBdt));
    }

    // Not positive, more than 2 decimals, and too large for decimal(18, 2).
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10.005)]
    [InlineData(1e16)]
    public void Validate_Should_ReturnError_WhenAPriceIsInvalid(double value)
    {
        decimal amount = (decimal)value;

        ValidationAssert.HasSingleError(AddValidator.Validate(ValidAddCommand with { PriceBdt = amount }), nameof(AddProductCommand.PriceBdt));
        ValidationAssert.HasSingleError(AddValidator.Validate(ValidAddCommand with { PriceUsd = amount }), nameof(AddProductCommand.PriceUsd));
        ValidationAssert.HasSingleError(EditValidator.Validate(ValidEditCommand with { PriceBdt = amount }), nameof(EditProductCommand.PriceBdt));
        ValidationAssert.HasSingleError(EditValidator.Validate(ValidEditCommand with { PriceUsd = amount }), nameof(EditProductCommand.PriceUsd));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenQuantityIsNegative()
    {
        ValidationAssert.HasSingleError(AddValidator.Validate(ValidAddCommand with { Quantity = -1 }), nameof(AddProductCommand.Quantity));
        ValidationAssert.HasSingleError(EditValidator.Validate(ValidEditCommand with { Quantity = -1 }), nameof(EditProductCommand.Quantity));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenCategoryIdIsEmpty()
    {
        ValidationAssert.HasSingleError(AddValidator.Validate(ValidAddCommand with { CategoryId = Guid.Empty }), nameof(AddProductCommand.CategoryId));
        ValidationAssert.HasSingleError(EditValidator.Validate(ValidEditCommand with { CategoryId = Guid.Empty }), nameof(EditProductCommand.CategoryId));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenEditIdIsEmpty()
    {
        ValidationResult result = EditValidator.Validate(ValidEditCommand with { Id = Guid.Empty });

        ValidationAssert.HasSingleError(result, nameof(EditProductCommand.Id));
    }
}
