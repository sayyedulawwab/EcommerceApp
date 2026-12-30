using Ecommerce.Application.Products.SearchProduct;
using Ecommerce.Domain.Products;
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

    [Theory]
    [InlineData("Colour:Red")]
    [InlineData(" Colour : Red ")]
    [InlineData("Ratio:4:3")]
    [InlineData("Note:\"100%\" \\")]
    public void Validate_Should_ReturnNoErrors_WhenSpecificationFilterHasANameAndAValue(string filter)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Spec = [filter] });

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Colour")]
    [InlineData(":Red")]
    [InlineData("Colour:")]
    [InlineData(" :Red")]
    [InlineData("Colour: ")]
    [InlineData("Colour:a\0b")]
    public void Validate_Should_ReturnError_WhenSpecificationFilterIsNotNameAndValue(string? filter)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Spec = ["Colour:Red", filter!] });

        ValidationAssert.HasSingleError(result, nameof(SearchProductQuery.Spec));
    }

    [Theory]
    [InlineData(ProductSpecification.MaxNameLength, ProductSpecification.MaxValueLength, true)]
    [InlineData(ProductSpecification.MaxNameLength + 1, 1, false)]
    [InlineData(1, ProductSpecification.MaxValueLength + 1, false)]
    public void Validate_Should_LimitTheNameAndValueOfASpecificationFilter(int nameLength, int valueLength, bool valid)
    {
        string filter = $"{new string('n', nameLength)}:{new string('v', valueLength)}";

        ValidationResult result = Validator.Validate(ValidQuery with { Spec = [filter] });

        Assert.Equal(valid, result.IsValid);
    }

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenThereAreAsManySpecificationFiltersAsAllowed()
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Spec = [.. Enumerable.Repeat("Colour:Red", SearchProductQueryValidator.MaxSpecificationFilters)] });

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenThereAreTooManySpecificationFilters()
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Spec = [.. Enumerable.Repeat("Colour:Red", SearchProductQueryValidator.MaxSpecificationFilters + 1)] });

        ValidationAssert.HasSingleError(result, nameof(SearchProductQuery.Spec));
        Assert.Equal("At most 10 specification filters are allowed", result.Errors[0].ErrorMessage);
    }
}
