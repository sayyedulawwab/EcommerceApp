using Ecommerce.Application.Products.GetProductFilters;
using FluentValidation.Results;

namespace Ecommerce.Application.UnitTests.Products;

public class GetProductFiltersQueryValidatorTests
{
    private static readonly GetProductFiltersQueryValidator Validator = new();
    private static readonly GetProductFiltersQuery ValidQuery = new(Guid.NewGuid(), null);

    [Theory]
    [InlineData(null)]
    [InlineData("Bangladesh")]
    [InlineData("International")]
    public void Validate_Should_ReturnNoErrors_WhenTheMarketIsKnownOrLeftOut(string? market)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Market = market });

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bangladesh")]
    [InlineData("Europe")]
    public void Validate_Should_ReturnError_WhenMarketIsUnknown(string market)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Market = market });

        ValidationAssert.HasSingleError(result, nameof(GetProductFiltersQuery.Market));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenCategoryIdIsMissing()
    {
        ValidationResult result = Validator.Validate(ValidQuery with { CategoryId = null });

        ValidationAssert.HasSingleError(result, nameof(GetProductFiltersQuery.CategoryId));
    }
}
