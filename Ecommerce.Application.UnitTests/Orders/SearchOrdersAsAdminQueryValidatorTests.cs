using Ecommerce.Application.Orders.SearchOrders;
using Ecommerce.Application.Orders.SearchOrdersAsAdmin;
using FluentValidation.Results;

namespace Ecommerce.Application.UnitTests.Orders;

public class SearchOrdersAsAdminQueryValidatorTests
{
    private static readonly SearchOrdersAsAdminQueryValidator Validator = new();
    private static readonly SearchOrdersAsAdminQuery ValidQuery = new(null, null, null, 1, 20);

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenThereAreNoFilters()
    {
        ValidationResult result = Validator.Validate(ValidQuery);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenEveryFilterIsSet()
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Status = "shipped", Paid = false, NeedsAttention = true });

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(SearchOrdersQueryValidator.MaxPage + 1)]
    public void Validate_Should_ReturnError_WhenPageIsOutOfRange(int page)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Page = page });

        ValidationAssert.HasSingleError(result, nameof(SearchOrdersAsAdminQuery.Page));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(SearchOrdersQueryValidator.MaxPageSize + 1)]
    public void Validate_Should_ReturnError_WhenPageSizeIsOutOfRange(int pageSize)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { PageSize = pageSize });

        ValidationAssert.HasSingleError(result, nameof(SearchOrdersAsAdminQuery.PageSize));
    }

    [Theory]
    [InlineData("Paid")]
    [InlineData("2")]
    [InlineData("6")]
    [InlineData("Placed,Packed")]
    public void Validate_Should_ReturnError_WhenStatusIsNotAnOrderStatus(string status)
    {
        ValidationResult result = Validator.Validate(ValidQuery with { Status = status });

        ValidationAssert.HasSingleError(result, nameof(SearchOrdersAsAdminQuery.Status));
    }
}
