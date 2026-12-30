using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.UnitTests.Orders;

public class OrderQuoteCalculatorTests
{
    private static readonly DateTime UtcNow = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Calculate_Should_TakeTheDiscountOffTheProductsAndAddTheFee()
    {
        Product mouse = CreateProduct(33.75m, 1m, quantity: 10);
        Product keyboard = CreateProduct(33.25m, 1m, quantity: 10);

        // 33.75 + 2 * 33.25 = 100.25. 10% is 10.025, rounded away from zero to 10.03.
        OrderQuote quote = Calculate([(mouse, 1), (keyboard, 2)], coupon: CreateCoupon(percentOff: 10));

        Assert.Equal(new Money(100.25m, Currency.Bdt), quote.Subtotal);
        Assert.Equal(new Money(10.03m, Currency.Bdt), quote.Discount);
        Assert.Equal(new Money(100m, Currency.Bdt), quote.DeliveryFee);
        Assert.Equal(new Money(190.22m, Currency.Bdt), quote.Total);
        Assert.Empty(quote.Problems);
    }

    [Fact]
    public void Calculate_Should_UseThePriceOfTheMarket()
    {
        Product keyboard = CreateProduct(1500m, 20m, quantity: 10);

        OrderQuote quote = Calculate([(keyboard, 2)], Market.International, deliveryFee: 20m);

        Assert.Equal(new Money(20m, Currency.Usd), Assert.Single(quote.Lines).UnitPrice);
        Assert.Equal(new Money(60m, Currency.Usd), quote.Total);
    }

    [Fact]
    public void Calculate_Should_NotCountALineWithAProblem()
    {
        Product keyboard = CreateProduct(100m, 1m, quantity: 10);
        Product usdOnly = CreateProduct(null, 5m, quantity: 10);
        Product scarce = CreateProduct(50m, 1m, quantity: 1);
        var unknown = ProductId.New();
        Dictionary<ProductId, Product> products = new[] { keyboard, usdOnly, scarce }.ToDictionary(product => product.Id);

        OrderQuote quote = OrderQuoteCalculator.Calculate(
            [(unknown, 1), (usdOnly.Id, 1), (scarce.Id, 2), (keyboard.Id, 1)],
            products, Market.Bangladesh, couponAsked: false, coupon: null, 100m, UtcNow);

        Assert.Equal(
            [
                new OrderQuoteProblem(OrderQuoteProblemCode.NotFound, unknown),
                new OrderQuoteProblem(OrderQuoteProblemCode.NotSoldInMarket, usdOnly.Id),
                new OrderQuoteProblem(OrderQuoteProblemCode.InsufficientStock, scarce.Id)
            ],
            quote.Problems);
        Assert.Equal([unknown, usdOnly.Id, scarce.Id, keyboard.Id], quote.Lines.Select(line => line.ProductId));
        Assert.Null(quote.Lines[0].Product);
        Assert.Null(quote.Lines[1].LineTotal);
        Assert.Equal(new Money(100m, Currency.Bdt), quote.Lines[2].LineTotal);
        Assert.Equal(new Money(100m, Currency.Bdt), quote.Subtotal);
        Assert.Equal(new Money(200m, Currency.Bdt), quote.Total);
    }

    [Fact]
    public void Calculate_Should_ChargeNothing_WhenNoLineCounts()
    {
        Product keyboard = CreateProduct(100m, 1m, quantity: 0);

        OrderQuote quote = Calculate([(keyboard, 1)], coupon: CreateCoupon(percentOff: 10));

        Assert.Equal(Money.Zero(Currency.Bdt), quote.Discount);
        Assert.Equal(Money.Zero(Currency.Bdt), quote.DeliveryFee);
        Assert.Equal(Money.Zero(Currency.Bdt), quote.Total);
    }

    [Fact]
    public void Calculate_Should_AddUpTheSameProductBeforeCheckingStock()
    {
        Product keyboard = CreateProduct(100m, 1m, quantity: 3);

        OrderQuote quote = Calculate([(keyboard, 2), (keyboard, 2)]);

        Assert.Equal(4, Assert.Single(quote.Lines).Quantity);
        Assert.Equal(OrderQuoteProblemCode.InsufficientStock, Assert.Single(quote.Problems).Code);
    }

    [Fact]
    public void Calculate_Should_ReportInsufficientStock_WhenTheAddedUpQuantityIsBeyondInt()
    {
        Product keyboard = CreateProduct(100m, 1m, quantity: int.MaxValue);

        OrderQuote quote = Calculate([(keyboard, int.MaxValue), (keyboard, int.MaxValue)]);

        Assert.Equal(int.MaxValue, Assert.Single(quote.Lines).Quantity);
        Assert.Equal(OrderQuoteProblemCode.InsufficientStock, Assert.Single(quote.Problems).Code);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Calculate_Should_ReportTheCoupon_WhenItIsMissingOrCanNotBeRedeemed(bool exists)
    {
        Product keyboard = CreateProduct(100m, 1m, quantity: 10);
        Coupon coupon = CreateCoupon(percentOff: 10);
        coupon.Redeem(UtcNow);

        OrderQuote quote = OrderQuoteCalculator.Calculate(
            [(keyboard.Id, 1)], new Dictionary<ProductId, Product> { [keyboard.Id] = keyboard }, Market.Bangladesh,
            couponAsked: true, exists ? coupon : null, 100m, UtcNow);

        Assert.Equal(new OrderQuoteProblem(OrderQuoteProblemCode.CouponInvalid, null), Assert.Single(quote.Problems));
        Assert.Equal(new Money(200m, Currency.Bdt), quote.Total);
    }

    [Fact]
    public void Calculate_Should_ChangeNothing()
    {
        Product keyboard = CreateProduct(100m, 1m, quantity: 10);
        Coupon coupon = CreateCoupon(percentOff: 10);

        Calculate([(keyboard, 2)], coupon: coupon);

        Assert.Equal(10, keyboard.Quantity);
        Assert.Equal(0, coupon.RedemptionCount);
    }

    private static OrderQuote Calculate(
        (Product Product, int Quantity)[] items,
        Market? market = null,
        Coupon? coupon = null,
        decimal deliveryFee = 100m)
    {
        return OrderQuoteCalculator.Calculate(
            [.. items.Select(item => (item.Product.Id, item.Quantity))],
            items.Select(item => item.Product).Distinct().ToDictionary(product => product.Id),
            market ?? Market.Bangladesh,
            couponAsked: coupon is not null,
            coupon,
            deliveryFee,
            UtcNow);
    }

    // One use, so a single redemption uses it up.
    private static Coupon CreateCoupon(int percentOff)
    {
        return OrderPlacementServiceTests.CreateCoupon(percentOff, maxRedemptions: 1);
    }

    private static Product CreateProduct(decimal? priceBdt, decimal? priceUsd, int quantity)
    {
        return Product.Create(
            ProductName.Create("Keyboard").Value,
            ProductDescription.Create("Mechanical keyboard").Value,
            ProductPrices.Create(priceBdt, priceUsd).Value,
            [],
            quantity,
            Ecommerce.Domain.Categories.CategoryId.New(),
            UtcNow).Value;
    }
}
