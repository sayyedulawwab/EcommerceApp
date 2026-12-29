using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.UnitTests.Products;

public class ProductPricesTests
{
    [Theory]
    [InlineData(1500, 20)]
    [InlineData(1500, null)]
    [InlineData(null, 20)]
    public void Create_Should_KeepBothPrices_WhenAtLeastOneIsSet(int? bdt, int? usd)
    {
        Result<ProductPrices> result = ProductPrices.Create(bdt, usd);

        Assert.True(result.IsSuccess);
        Assert.Equal(bdt, result.Value.Bdt);
        Assert.Equal(usd, result.Value.Usd);
    }

    [Fact]
    public void Create_Should_ReturnPriceRequired_WhenBothAreNull()
    {
        Result<ProductPrices> result = ProductPrices.Create(null, null);

        Assert.Equal(ProductErrors.PriceRequired, result.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10.005)]
    [InlineData(1e16)]
    public void Create_Should_ReturnInvalidPrice_WhenAPriceIsInvalid(double amount)
    {
        Assert.Equal(ProductErrors.InvalidPrice, ProductPrices.Create((decimal)amount, 10m).Error);
        Assert.Equal(ProductErrors.InvalidPrice, ProductPrices.Create(10m, (decimal)amount).Error);
    }

    [Fact]
    public void Create_Should_Succeed_WhenAPriceIsTheLargestTheColumnHolds()
    {
        Assert.True(ProductPrices.Create(ProductPrices.MaxAmount, 0.01m).IsSuccess);
    }

    [Fact]
    public void PreferredPrice_Should_BeTheBdtPrice_WhenThereIsOne()
    {
        ProductPrices prices = ProductPrices.Create(1500m, 20m).Value;

        Assert.Equal(new Money(1500m, Currency.Bdt), prices.PreferredPrice());
    }

    [Fact]
    public void PreferredPrice_Should_BeTheUsdPrice_WhenThereIsNoBdtPrice()
    {
        ProductPrices prices = ProductPrices.Create(null, 20m).Value;

        Assert.Equal(new Money(20m, Currency.Usd), prices.PreferredPrice());
    }
}
