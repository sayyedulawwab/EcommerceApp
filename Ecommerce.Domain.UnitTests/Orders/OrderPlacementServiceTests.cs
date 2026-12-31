using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Orders.Events;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Users;

namespace Ecommerce.Domain.UnitTests.Orders;

public class OrderPlacementServiceTests
{
    private static readonly DateTime UtcNow = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Place_Should_AddTheLinesAndTheFeeAndTakeStock()
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 10);
        Product mouse = CreateProduct(25m, Currency.Bdt, quantity: 5);
        var userId = UserId.New();
        OrderCheckout checkout = Checkout(Market.Bangladesh, fee: 60m, expectedTotal: 335m);

        Result<Order> result = Place(userId, [(keyboard, 2), (mouse, 3)], coupon: null, checkout);

        Order order = result.Value;
        Assert.Equal(userId, order.UserId);
        Assert.Equal(new Money(335m, Currency.Bdt), order.TotalPrice);
        Assert.Equal(60m, order.DeliveryFee);
        Assert.Equal(Market.Bangladesh, order.Market);
        Assert.Equal(PaymentMethod.CashOnDelivery, order.PaymentMethod);
        Assert.Equal(checkout.Address, order.ShippingAddress);
        Assert.Equal([2, 3], order.OrderItems.Select(item => item.Quantity));
        Assert.Equal(8, keyboard.Quantity);
        Assert.Equal(2, mouse.Quantity);
        Assert.Equal(Money.Zero(Currency.Bdt), order.Discount);
        Assert.Null(order.CouponId);
        Assert.Equal(new OrderPlacedDomainEvent(order.Id), Assert.Single(order.PullDomainEvents()));
    }

    [Theory]
    [InlineData("Bangladesh", 1500)]
    [InlineData("International", 20)]
    public void Place_Should_UseThePriceOfTheMarket(string name, int price)
    {
        Product keyboard = CreateProduct(ProductPrices.Create(1500m, 20m).Value, quantity: 10);
        Market market = Market.FromName(name).Value;

        Order order = Place([(keyboard, 2)], coupon: null, Checkout(market, fee: 20m, expectedTotal: (price * 2) + 20)).Value;

        Assert.Equal(new Money(price, market.Currency), Assert.Single(order.OrderItems).UnitPrice);
        Assert.Equal(new Money((price * 2) + 20, market.Currency), order.TotalPrice);
    }

    [Fact]
    public void Place_Should_StoreThePriceAtPlacement_WhenTheProductPriceChangesLater()
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 10);

        Order order = Place([(keyboard, 1)], coupon: null, Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 100m)).Value;
        Product.Update(keyboard, keyboard.Name, keyboard.Description, PricesIn(Currency.Bdt, 150m), [], keyboard.Quantity, keyboard.Quantity, keyboard.CategoryId, UtcNow);

        Assert.Equal(100m, order.OrderItems[0].UnitPrice.Amount);
    }

    [Fact]
    public void Place_Should_MakeOneLineAndTakeStockOnce_WhenAProductIsSentTwice()
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 5);

        Order order = Place([(keyboard, 2), (keyboard, 3)], coupon: null, Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 500m)).Value;

        Assert.Equal(5, Assert.Single(order.OrderItems).Quantity);
        Assert.Equal(0, keyboard.Quantity);
    }

    [Fact]
    public void Place_Should_ApplyTheDiscountToTheProductsAndCountTheUse()
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 10);
        Coupon coupon = CreateCoupon(percentOff: 10, maxRedemptions: 5);

        Order order = Place([(keyboard, 2)], coupon, Checkout(Market.Bangladesh, fee: 60m, expectedTotal: 240m)).Value;

        Assert.Equal(new Money(20m, Currency.Bdt), order.Discount);
        Assert.Equal(new Money(240m, Currency.Bdt), order.TotalPrice);
        Assert.Equal(coupon.Id, order.CouponId);
        Assert.Equal(1, coupon.RedemptionCount);
    }

    [Theory]
    [InlineData(60, 60)]
    [InlineData(0, 0)]
    public void Place_Should_LeaveOnlyTheFee_WhenTheCouponTakesEverything(int fee, int total)
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 10);

        Order order = Place([(keyboard, 1)], CreateCoupon(percentOff: 100, maxRedemptions: 1), Checkout(Market.Bangladesh, fee, total)).Value;

        Assert.Equal(new Money(total, Currency.Bdt), order.TotalPrice);
    }

    [Fact]
    public void Place_Should_ReturnTotalChanged_AndChangeNothing()
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 10);
        Coupon coupon = CreateCoupon(percentOff: 10, maxRedemptions: 5);

        Result<Order> result = Place([(keyboard, 2)], coupon, Checkout(Market.Bangladesh, fee: 60m, expectedTotal: 239.99m));

        Assert.Equal(OrderErrors.TotalChanged, result.Error);
        Assert.Equal(10, keyboard.Quantity);
        Assert.Equal(0, coupon.RedemptionCount);
    }

    [Fact]
    public void Place_Should_ReturnInsufficientStock_AndChangeNothing()
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 10);
        Product mouse = CreateProduct(25m, Currency.Bdt, quantity: 1);
        Coupon coupon = CreateCoupon(percentOff: 10, maxRedemptions: 5);

        Result<Order> result = Place([(keyboard, 2), (mouse, 2)], coupon, Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 225m));

        Assert.Equal(ProductErrors.InsufficientStock, result.Error);
        Assert.Equal(10, keyboard.Quantity);
        Assert.Equal(1, mouse.Quantity);
        Assert.Equal(0, coupon.RedemptionCount);
    }

    [Fact]
    public void Place_Should_ReturnInsufficientStock_WhenTheSameProductTwiceIsAboveTheStock()
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 3);

        Result<Order> result = Place([(keyboard, 2), (keyboard, 2)], coupon: null, Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 400m));

        Assert.Equal(ProductErrors.InsufficientStock, result.Error);
        Assert.Equal(3, keyboard.Quantity);
    }

    [Fact]
    public void Place_Should_ReturnNotSoldInMarket_WhenAProductHasNoPriceThere()
    {
        Product bdtCable = CreateProduct(500m, Currency.Bdt, quantity: 10);
        Product usdKeyboard = CreateProduct(100m, Currency.Usd, quantity: 10);

        Result<Order> result = Place([(bdtCable, 1), (usdKeyboard, 1)], coupon: null, Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 500m));

        Assert.Equal(ProductErrors.NotSoldInMarket, result.Error);
        Assert.Equal(10, bdtCable.Quantity);
        Assert.Equal(10, usdKeyboard.Quantity);
    }

    [Fact]
    public void Place_Should_ReturnNotFound_WhenThereIsNoSuchProduct()
    {
        Result<Order> result = OrderPlacementService.Place(
            UserId.New(), [(ProductId.New(), 1)], new Dictionary<ProductId, Product>(), coupon: null,
            Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 0m), UtcNow);

        Assert.Equal(ProductErrors.NotFound, result.Error);
    }

    [Fact]
    public void Place_Should_ReturnTheCouponsReason_WhenTheCouponIsUsedUp()
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 10);
        Coupon coupon = CreateCoupon(percentOff: 10, maxRedemptions: 1);
        coupon.Redeem(UtcNow);

        Result<Order> result = Place([(keyboard, 1)], coupon, Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 90m));

        Assert.Equal(CouponErrors.UsageLimitReached, result.Error);
        Assert.Equal(10, keyboard.Quantity);
    }

    [Fact]
    public void Place_Should_ReturnCountryNotInMarket_WhenTheAddressIsOutsideTheMarket()
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 10);
        OrderCheckout checkout = Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 100m) with { Address = CreateAddress("US") };

        Result<Order> result = Place([(keyboard, 1)], coupon: null, checkout);

        Assert.Equal(OrderErrors.CountryNotInMarket, result.Error);
    }

    [Fact]
    public void Place_Should_ReturnEmptyClientOrderId_WhenTheIdIsEmpty()
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 10);
        OrderCheckout checkout = Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 100m) with { ClientOrderId = Guid.Empty };

        Result<Order> result = Place([(keyboard, 1)], coupon: null, checkout);

        Assert.Equal(OrderErrors.EmptyClientOrderId, result.Error);
        Assert.Equal(10, keyboard.Quantity);
    }

    [Fact]
    public void Place_Should_ReturnEmpty_WhenThereAreNoItems()
    {
        Result<Order> result = Place([], coupon: null, Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 0m));

        Assert.Equal(OrderErrors.Empty, result.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Place_Should_ReturnInvalidQuantity_WhenAQuantityIsNotPositive(int quantity)
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 10);

        Result<Order> result = Place([(keyboard, quantity)], coupon: null, Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 0m));

        Assert.Equal(OrderErrors.InvalidQuantity, result.Error);
    }

    [Fact]
    public void Place_Should_ReturnTooManyItems_AboveTheLimit()
    {
        Product keyboard = CreateProduct(100m, Currency.Bdt, quantity: 1000);

        Result<Order> result = Place(
            [.. Enumerable.Repeat((keyboard, 1), OrderQuoteCalculator.MaxItems + 1)],
            coupon: null,
            Checkout(Market.Bangladesh, fee: 0m, expectedTotal: 0m));

        Assert.Equal(OrderErrors.TooManyItems, result.Error);
    }

    [Fact]
    public void Place_Should_ReturnTotalTooLarge_WhenTheTotalDoesNotFitTheColumn()
    {
        Product keyboard = CreateProduct(ProductPrices.MaxAmount, Currency.Bdt, quantity: 2);

        Result<Order> result = Place(
            [(keyboard, 2)], coupon: null, Checkout(Market.Bangladesh, fee: 0m, expectedTotal: ProductPrices.MaxAmount * 2));

        Assert.Equal(OrderErrors.TotalTooLarge, result.Error);
        Assert.Equal(2, keyboard.Quantity);
    }

    // An order in the International market, free of delivery, for tests that are about something else.
    internal static Order PlaceInternational((Product Product, int Quantity)[] lines, Coupon? coupon)
    {
        decimal subtotal = lines.Sum(line => line.Product.Prices!.Usd!.Value * line.Quantity);
        decimal discount = coupon?.CalculateDiscount(new Money(subtotal, Currency.Usd)).Amount ?? 0;

        return Place(lines, coupon, Checkout(Market.International, fee: 0m, subtotal - discount)).Value;
    }

    internal static Coupon CreateCoupon(int percentOff, int maxRedemptions)
    {
        return Coupon.Create(CouponCode.Create("SAVE10").Value, percentOff, UtcNow.AddDays(-1), UtcNow.AddDays(30), maxRedemptions, UtcNow).Value;
    }

    internal static Product CreateProduct(decimal priceAmount, Currency currency, int quantity)
    {
        return CreateProduct(PricesIn(currency, priceAmount), quantity);
    }

    // A price in one currency only, so the product is sold in one market.
    internal static ProductPrices PricesIn(Currency currency, decimal amount)
    {
        return ProductPrices.Create(
            currency == Currency.Bdt ? amount : null,
            currency == Currency.Usd ? amount : null).Value;
    }

    internal static OrderCheckout Checkout(Market market, decimal fee, decimal expectedTotal)
    {
        return new OrderCheckout(
            market,
            PaymentMethod.CashOnDelivery,
            CreateAddress(market == Market.Bangladesh ? "BD" : "US"),
            fee,
            expectedTotal,
            Guid.CreateVersion7());
    }

    private static Address CreateAddress(string country)
    {
        return Address.Create("Ayesha Rahman", "01700000000", "12 Lake Road", null, "Dhaka", "1205", country).Value;
    }

    private static Product CreateProduct(ProductPrices prices, int quantity)
    {
        return Product.Create(
            ProductName.Create("Keyboard").Value,
            ProductDescription.Create("Mechanical keyboard").Value,
            prices,
            [],
            quantity,
            CategoryId.New(),
            UtcNow).Value;
    }

    private static Result<Order> Place((Product Product, int Quantity)[] lines, Coupon? coupon, OrderCheckout checkout)
    {
        return Place(UserId.New(), lines, coupon, checkout);
    }

    private static Result<Order> Place(UserId userId, (Product Product, int Quantity)[] lines, Coupon? coupon, OrderCheckout checkout)
    {
        return OrderPlacementService.Place(
            userId,
            [.. lines.Select(line => (line.Product.Id, line.Quantity))],
            lines.Select(line => line.Product).Distinct().ToDictionary(product => product.Id),
            coupon,
            checkout,
            UtcNow);
    }
}
