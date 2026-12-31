using Ecommerce.Application.Shop;
using Microsoft.Extensions.Options;

namespace Ecommerce.Application.UnitTests.Shop;

public class ShopOptionsValidatorTests
{
    private static readonly ShopOptionsValidator Validator = new();

    // 0 is a free delivery, and the largest amount the column holds is still a fee.
    [Theory]
    [InlineData("0")]
    [InlineData("99.50")]
    [InlineData("9999999999999999.99")]
    public void Validate_Should_Succeed_WhenTheFeeFits(string fee)
    {
        ShopOptions options = CreateOptions(decimal.Parse(fee, System.Globalization.CultureInfo.InvariantCulture));

        Assert.True(Validator.Validate(null, options).Succeeded);
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("10.005")]
    [InlineData("10000000000000000")]
    public void Validate_Should_NameTheSetting_WhenTheFeeDoesNotFit(string fee)
    {
        ShopOptions options = CreateOptions(decimal.Parse(fee, System.Globalization.CultureInfo.InvariantCulture));

        ValidateOptionsResult result = Validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.StartsWith("Shop:DeliveryFees:Bangladesh ", Assert.Single(result.Failures), StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_Should_NameEveryMissingSetting_WhenThereAreNoFees()
    {
        var options = new ShopOptions();
        options.DeliveryFees["Bangladesh"] = null;

        ValidateOptionsResult result = Validator.Validate(null, options);

        Assert.Equal(
            ["Shop:DeliveryFees:Bangladesh is required, as a number.", "Shop:DeliveryFees:International is required, as a number."],
            result.Failures);
    }

    private static ShopOptions CreateOptions(decimal bangladeshFee)
    {
        var options = new ShopOptions();
        options.DeliveryFees["Bangladesh"] = bangladeshFee;
        options.DeliveryFees["International"] = 20m;

        return options;
    }
}
