using Ecommerce.Application.Orders.PlaceOrder;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using FluentValidation.Results;

namespace Ecommerce.Application.UnitTests.Orders;

public class PlaceOrderCommandValidatorTests
{
    private static readonly PlaceOrderCommandValidator Validator = new();

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenCommandIsValid()
    {
        ValidationResult result = Validator.Validate(CreateCommand());

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_Should_ReturnNoErrors_ForAnInternationalOnlineOrderWithACoupon()
    {
        PlaceOrderCommand command = CreateCommand() with
        {
            Market = "International",
            PaymentMethod = "Online",
            Address = CreateAddress() with { Country = "US", Line2 = null, PostalCode = null },
            ExpectedTotal = 0,
            CouponCode = "SAVE10",
        };

        // Whether the market offers the method is checked by the handler.
        Assert.True(Validator.Validate(command).IsValid);
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenUserIdIsEmpty()
    {
        ValidationResult result = Validator.Validate(CreateCommand() with { UserId = Guid.Empty });

        ValidationAssert.HasSingleError(result, nameof(PlaceOrderCommand.UserId));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenTheClientOrderIdIsEmpty()
    {
        ValidationResult result = Validator.Validate(CreateCommand() with { ClientOrderId = Guid.Empty });

        ValidationAssert.HasSingleError(result, nameof(PlaceOrderCommand.ClientOrderId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("bangladesh")]
    public void Validate_Should_ReturnError_WhenTheMarketIsUnknown(string market)
    {
        ValidationAssert.HasSingleError(Validator.Validate(CreateCommand() with { Market = market }), nameof(PlaceOrderCommand.Market));
    }

    [Theory]
    [InlineData("")]
    [InlineData("cashondelivery")]
    [InlineData("1")]
    public void Validate_Should_ReturnError_WhenThePaymentMethodIsUnknown(string paymentMethod)
    {
        ValidationResult result = Validator.Validate(CreateCommand() with { PaymentMethod = paymentMethod });

        ValidationAssert.HasSingleError(result, nameof(PlaceOrderCommand.PaymentMethod));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenTheExpectedTotalIsNegative()
    {
        ValidationResult result = Validator.Validate(CreateCommand() with { ExpectedTotal = -0.01m });

        ValidationAssert.HasSingleError(result, nameof(PlaceOrderCommand.ExpectedTotal));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenThereAreNoItems()
    {
        ValidationResult result = Validator.Validate(CreateCommand() with { Items = [] });

        ValidationAssert.HasSingleError(result, nameof(PlaceOrderCommand.Items));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenThereAreTooManyItems()
    {
        // Null items: were they still checked one by one, each would add an error of its own.
        List<OrderStockItem> items = [.. Enumerable.Repeat<OrderStockItem>(null!, OrderQuoteCalculator.MaxItems + 1)];

        ValidationResult result = Validator.Validate(CreateCommand() with { Items = items });

        ValidationAssert.HasSingleError(result, nameof(PlaceOrderCommand.Items));
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenCouponCodeIsLongerThanMaxLength()
    {
        ValidationResult result = Validator.Validate(CreateCommand() with { CouponCode = new string('A', CouponCode.MaxLength + 1) });

        ValidationAssert.HasSingleError(result, nameof(PlaceOrderCommand.CouponCode));
    }

    [Fact]
    public void Validate_Should_ReturnErrorForTheItem_WhenAnItemHasNoProductId()
    {
        PlaceOrderCommand command = CreateCommand() with
        {
            Items = [new OrderStockItem(Guid.CreateVersion7(), 1), new OrderStockItem(Guid.Empty, 1)],
        };

        ValidationAssert.HasSingleError(Validator.Validate(command), "Items[1].ProductId");
    }

    [Fact]
    public void Validate_Should_ReturnErrorForTheItem_WhenAnItemIsNull()
    {
        PlaceOrderCommand command = CreateCommand() with { Items = [new OrderStockItem(Guid.CreateVersion7(), 1), null!] };

        ValidationAssert.HasSingleError(Validator.Validate(command), "Items[1]");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_Should_ReturnErrorForTheItem_WhenAnItemQuantityIsNotPositive(int quantity)
    {
        PlaceOrderCommand command = CreateCommand() with { Items = [new OrderStockItem(Guid.CreateVersion7(), quantity)] };

        ValidationAssert.HasSingleError(Validator.Validate(command), "Items[0].Quantity");
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenThereIsNoAddress()
    {
        ValidationResult result = Validator.Validate(CreateCommand() with { Address = null! });

        ValidationAssert.HasSingleError(result, nameof(PlaceOrderCommand.Address));
    }

    [Theory]
    [InlineData("FullName", Address.FullNameMaxLength)]
    [InlineData("Phone", Address.PhoneMaxLength)]
    [InlineData("Line1", Address.LineMaxLength)]
    [InlineData("Line2", Address.LineMaxLength)]
    [InlineData("City", Address.CityMaxLength)]
    [InlineData("PostalCode", Address.PostalCodeMaxLength)]
    public void Validate_Should_ReturnError_WhenAnAddressFieldIsTooLong_WithoutRepeatingIt(string field, int maxLength)
    {
        string value = new('7', maxLength + 1);

        ValidationResult result = Validator.Validate(CreateCommand() with { Address = WithField(field, value) });

        ValidationAssert.HasSingleError(result, "Address." + field);
        Assert.DoesNotContain(value, result.Errors[0].ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("FullName")]
    [InlineData("Phone")]
    [InlineData("Line1")]
    [InlineData("City")]
    public void Validate_Should_ReturnError_WhenARequiredAddressFieldIsBlank(string field)
    {
        ValidationResult result = Validator.Validate(CreateCommand() with { Address = WithField(field, " ") });

        ValidationAssert.HasSingleError(result, "Address." + field);
    }

    [Theory]
    [InlineData("FullName")]
    [InlineData("Phone")]
    [InlineData("Line1")]
    [InlineData("Line2")]
    [InlineData("City")]
    [InlineData("PostalCode")]
    public void Validate_Should_ReturnError_WhenAnAddressFieldHasANulCharacter_WithoutRepeatingIt(string field)
    {
        ValidationResult result = Validator.Validate(CreateCommand() with { Address = WithField(field, "typed\0text") });

        ValidationAssert.HasSingleError(result, "Address." + field);
        Assert.DoesNotContain("typed", result.Errors[0].ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Bangladesh", "US")]
    [InlineData("International", "BD")]
    [InlineData("Bangladesh", "XX")]
    [InlineData("Bangladesh", "bd")]
    public void Validate_Should_ReturnError_WhenTheCountryIsUnknownOrOutsideTheMarket(string market, string country)
    {
        PlaceOrderCommand command = CreateCommand() with { Market = market, Address = CreateAddress() with { Country = country } };

        ValidationAssert.HasSingleError(Validator.Validate(command), "Address.Country");
    }

    private static OrderAddress WithField(string field, string value)
    {
        OrderAddress address = CreateAddress();

        return field switch
        {
            "FullName" => address with { FullName = value },
            "Phone" => address with { Phone = value },
            "Line1" => address with { Line1 = value },
            "Line2" => address with { Line2 = value },
            "City" => address with { City = value },
            _ => address with { PostalCode = value },
        };
    }

    private static OrderAddress CreateAddress()
    {
        return new OrderAddress("Ayesha Rahman", "01700000000", "12 Lake Road", "Flat 3", "Dhaka", "1205", "BD");
    }

    // A new list each time, so no test can change another test's command.
    private static PlaceOrderCommand CreateCommand()
    {
        return new PlaceOrderCommand(
            Guid.CreateVersion7(), "Bangladesh", [new OrderStockItem(Guid.CreateVersion7(), 2)], "CashOnDelivery", CreateAddress(), 300m, Guid.CreateVersion7());
    }
}
