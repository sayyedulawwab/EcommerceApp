using Ecommerce.Application.Products.SearchProduct;
using FluentValidation.Results;

namespace Ecommerce.Application.UnitTests.Products;

public class SearchProductQueryValidatorTests
{
    private static readonly SearchProductQueryValidator Validator = new();
    private static readonly SearchProductQuery ValidQuery = new(null, null, null, null, 1, 20, null, null, null);

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenOnlyThePagingIsSet()
    {
        ValidationResult result = Validator.Validate(ValidQuery);

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("PriceAmount")]
    [InlineData("CreatedOnUtc")]
    public void Validate_Should_ReturnNoErrors_WhenSortColumnIsAllowed(string sortColumn)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { SortColumn = sortColumn, Market = "Bangladesh" });

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("Bangladesh")]
    [InlineData("International")]
    public void Validate_Should_ReturnNoErrors_WhenFilteringAndSortingByPriceInAMarket(string market)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Market = market, MinPrice = 10, MaxPrice = 100, SortColumn = "PriceAmount" });

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("CreatedOnUtc")]
    public void Validate_Should_ReturnNoErrors_WhenSortingByAnotherColumnWithoutAMarket(string sortColumn)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { SortColumn = sortColumn });

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bangladesh")]
    [InlineData("INTERNATIONAL")]
    [InlineData("BDT")]
    [InlineData("Europe")]
    public void Validate_Should_ReturnError_WhenMarketIsUnknown(string market)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Market = market });

        ValidationAssert.HasSingleError(result, nameof(SearchProductQuery.Market));
        Assert.Equal("Market must be one of: Bangladesh, International", result.Errors[0].ErrorMessage);
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenMinPriceHasNoMarket()
    {
        ValidationResult result = Validator.Validate(ValidQuery with { MinPrice = 10 });

        ValidationAssert.HasSingleError(result, nameof(SearchProductQuery.MinPrice));
        Assert.Equal("Choose a market to filter by price", result.Errors[0].ErrorMessage);
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenMaxPriceHasNoMarket()
    {
        ValidationResult result = Validator.Validate(ValidQuery with { MaxPrice = 10 });

        ValidationAssert.HasSingleError(result, nameof(SearchProductQuery.MaxPrice));
        Assert.Equal("Choose a market to filter by price", result.Errors[0].ErrorMessage);
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenPriceSortHasNoMarket()
    {
        ValidationResult result = Validator.Validate(ValidQuery with { SortColumn = "PriceAmount" });

        ValidationAssert.HasSingleError(result, nameof(SearchProductQuery.SortColumn));
        Assert.Equal("Choose a market to sort by price", result.Errors[0].ErrorMessage);
    }

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenPageSizeIsTheMaximum()
    {
        ValidationResult result = Validator.Validate(ValidQuery with { PageSize = SearchProductQueryValidator.MaxPageSize });

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenPagingIsZero()
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Page = 0, PageSize = 0 });

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenPageSizeIsOverTheMaximum()
    {
        ValidationResult result = Validator.Validate(ValidQuery with { PageSize = SearchProductQueryValidator.MaxPageSize + 1 });

        ValidationAssert.HasSingleError(result, nameof(SearchProductQuery.PageSize));
    }

    [Theory]
    [InlineData("Quantity")]
    [InlineData("name")]
    [InlineData("created_on_utc; DROP TABLE products")]
    public void Validate_Should_ReturnError_WhenSortColumnIsNotAllowed(string sortColumn)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { SortColumn = sortColumn });

        ValidationAssert.HasSingleError(result, nameof(SearchProductQuery.SortColumn));
    }

    [Theory]
    [InlineData("key")]
    [InlineData("100%")]
    [InlineData("   ")]
    public void Validate_Should_ReturnNoErrors_WhenKeywordIsLongEnoughOrBlank(string keyword)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Keyword = keyword });

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("e")]
    [InlineData("ab")]
    [InlineData(" ab ")]
    public void Validate_Should_ReturnError_WhenKeywordIsShorterThanTheMinimum(string keyword)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Keyword = keyword });

        ValidationAssert.HasSingleError(result, nameof(SearchProductQuery.Keyword));
    }
}
