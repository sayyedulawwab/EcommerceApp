using Ecommerce.Application.Orders.GetOrderQuote;
using Ecommerce.Domain.Orders;
using FluentValidation.Results;

namespace Ecommerce.Application.UnitTests.Orders;

public class GetOrderQuoteQueryValidatorTests
{
    private static readonly GetOrderQuoteQueryValidator Validator = new();

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenQueryIsValid()
    {
        Assert.True(Validator.Validate(CreateQuery()).IsValid);
    }

    // A code that can't be used is a problem in the quote, not a refused request.
    [Theory]
    [InlineData("")]
    [InlineData("not a code!")]
    public void Validate_Should_ReturnNoErrors_WhenTheCouponCodeIsBadlyFormed(string code)
    {
        Assert.True(Validator.Validate(CreateQuery() with { CouponCode = code }).IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bangladesh")]
    [InlineData("Mars")]
    public void Validate_Should_ReturnError_WhenTheMarketIsUnknown(string market)
    {
        ValidationAssert.HasSingleError(Validator.Validate(CreateQuery() with { Market = market }), nameof(GetOrderQuoteQuery.Market));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenThereAreNoItems()
    {
        ValidationAssert.HasSingleError(Validator.Validate(CreateQuery() with { Items = [] }), nameof(GetOrderQuoteQuery.Items));
    }

    [Fact]
    public void Validate_Should_AllowTheMostItems_AndNoMore()
    {
        List<OrderQuoteItem> items = [.. Enumerable.Range(0, OrderQuoteCalculator.MaxItems).Select(_ => new OrderQuoteItem(Guid.CreateVersion7(), 1))];

        Assert.True(Validator.Validate(CreateQuery() with { Items = items }).IsValid);

        items.Add(new OrderQuoteItem(Guid.CreateVersion7(), 1));
        ValidationResult result = Validator.Validate(CreateQuery() with { Items = items });

        ValidationAssert.HasSingleError(result, nameof(GetOrderQuoteQuery.Items));
    }

    // Anyone can send a quote, so a long list of bad items must not become as long a list of errors.
    [Fact]
    public void Validate_Should_ReturnOneError_WhenThereAreTooManyBadItems()
    {
        List<OrderQuoteItem> items = [.. Enumerable.Range(0, OrderQuoteCalculator.MaxItems + 1).Select(_ => new OrderQuoteItem(Guid.Empty, 0))];

        ValidationAssert.HasSingleError(Validator.Validate(CreateQuery() with { Items = items }), nameof(GetOrderQuoteQuery.Items));
    }

    [Fact]
    public void Validate_Should_ReturnErrorForTheItem_WhenAnItemIsNull()
    {
        GetOrderQuoteQuery query = CreateQuery() with { Items = [new OrderQuoteItem(Guid.CreateVersion7(), 1), null!] };

        ValidationAssert.HasSingleError(Validator.Validate(query), "Items[1]");
    }

    [Fact]
    public void Validate_Should_ReturnErrorForTheItem_WhenAnItemHasNoProductId()
    {
        GetOrderQuoteQuery query = CreateQuery() with { Items = [new OrderQuoteItem(Guid.Empty, 1)] };

        ValidationAssert.HasSingleError(Validator.Validate(query), "Items[0].ProductId");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_Should_ReturnErrorForTheItem_WhenAQuantityIsNotPositive(int quantity)
    {
        GetOrderQuoteQuery query = CreateQuery() with { Items = [new OrderQuoteItem(Guid.CreateVersion7(), quantity)] };

        ValidationAssert.HasSingleError(Validator.Validate(query), "Items[0].Quantity");
    }

    // A new list each time, so no test can change another test's query.
    private static GetOrderQuoteQuery CreateQuery()
    {
        return new GetOrderQuoteQuery("Bangladesh", [new OrderQuoteItem(Guid.CreateVersion7(), 2)]);
    }
}
