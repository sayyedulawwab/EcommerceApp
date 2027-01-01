using Ecommerce.Application.Payments;
using Ecommerce.Domain.Shared;
using Microsoft.Extensions.Options;

namespace Ecommerce.Application.UnitTests.Payments;

public class OnlinePaymentOptionsValidatorTests
{
    private static readonly OnlinePaymentOptionsValidator Validator = new();

    [Theory]
    [InlineData(null)]
    [InlineData("https://shop.example.test")]
    [InlineData("https://shop.example.test/")]
    [InlineData("http://localhost:5173")]
    public void Validate_Should_Succeed_WhenTheShopUrlIsAnOriginOrMissing(string? shop)
    {
        var options = new OnlinePaymentOptions { ShopUrl = Address(shop) };

        Assert.True(Validator.Validate(null, options).Succeeded);
    }

    [Theory]
    [InlineData("shop.example.test")]
    [InlineData("ftp://shop.example.test")]
    [InlineData("https://shop.example.test/store")]
    [InlineData("https://shop.example.test?from=gateway")]
    [InlineData("https://shop.example.test#orders")]
    [InlineData("https://user@shop.example.test")]
    public void Validate_Should_NameTheSetting_WhenTheShopUrlIsNotAnOrigin(string shop)
    {
        var options = new OnlinePaymentOptions { ShopUrl = Address(shop) };

        ValidateOptionsResult result = Validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("Payments:ShopUrl", Assert.Single(result.Failures), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("-0.01", 30, "Payments:MinimumAmountBdt")]
    [InlineData("10.005", 30, "Payments:MinimumAmountBdt")]
    [InlineData("10", 0, "Payments:WindowMinutes")]
    [InlineData("10", 1441, "Payments:WindowMinutes")]
    public void Validate_Should_NameTheSetting_WhenAnAmountOrTheWindowDoesNotFit(string minimum, int windowMinutes, string setting)
    {
        var options = new OnlinePaymentOptions
        {
            MinimumAmountBdt = decimal.Parse(minimum, System.Globalization.CultureInfo.InvariantCulture),
            WindowMinutes = windowMinutes,
        };

        ValidateOptionsResult result = Validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(setting, Assert.Single(result.Failures), StringComparison.Ordinal);
    }

    [Fact]
    public void MinimumFor_Should_GiveTheDefaults_WhenNothingIsSet()
    {
        var options = new OnlinePaymentOptions();

        Assert.Equal(10m, options.MinimumFor(Market.Bangladesh));
        Assert.Equal(1m, options.MinimumFor(Market.International));
        Assert.Equal(30, options.WindowMinutes);
    }

    private static Uri? Address(string? address) => address is null ? null : new Uri(address, UriKind.RelativeOrAbsolute);
}
