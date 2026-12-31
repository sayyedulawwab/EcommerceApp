using System.Net;
using System.Net.Http.Json;
using Ecommerce.API.Controllers.Orders;
using Ecommerce.Application.Orders.GetOrderQuote;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Products;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Orders;

public sealed class GetOrderQuoteTests
{
    private readonly IntegrationTestFactory _factory;

    public GetOrderQuoteTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetOrderQuote_ShouldReturnTheTotals_WhenACouponIsUsed()
    {
        // Arrange
        (Product mouse, Product keyboard) = await SeedAsync(CouponData.Create(percentOff: 10));

        // Act: 33.75 + 2 * 33.25 = 100.25. 10% is 10.025, rounded away from zero to 10.03.
        OrderQuoteResponse quote = await QuoteAsync(_factory.Client, "Bangladesh", "save10", (mouse.Id.Value, 1), (keyboard.Id.Value, 2));

        // Assert
        Assert.Equal(100.25m, quote.Subtotal);
        Assert.Equal(10.03m, quote.Discount);
        Assert.Equal(100m, quote.DeliveryFee);
        Assert.Equal(190.22m, quote.Total);
        Assert.Equal("BDT", quote.Currency);
        Assert.Empty(quote.Problems);

        Assert.Equal([mouse.Id.Value, keyboard.Id.Value], quote.Lines.Select(line => line.ProductId));
        OrderQuoteLineResponse line = quote.Lines[1];
        Assert.Equal("Keyboard", line.Name);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(33.25m, line.UnitPrice);
        Assert.Equal(10, line.Stock);
        Assert.Equal(66.50m, line.LineTotal);
    }

    [Fact]
    public async Task GetOrderQuote_ShouldLeaveStockAndCouponUsesUnchanged()
    {
        // Arrange
        (Product mouse, _) = await SeedAsync(CouponData.Create(maxRedemptions: 1));

        // Act
        OrderQuoteResponse first = await QuoteAsync(_factory.Client, "Bangladesh", "SAVE10", (mouse.Id.Value, 2));
        OrderQuoteResponse second = await QuoteAsync(_factory.Client, "Bangladesh", "SAVE10", (mouse.Id.Value, 2));

        // Assert
        Assert.Empty(first.Problems);
        Assert.Empty(second.Problems);

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();

            Assert.Equal(10, (await db.Set<Product>().AsNoTracking().SingleAsync(p => p.Id == mouse.Id)).Quantity);
            Assert.Equal(0, (await db.Set<Coupon>().AsNoTracking().SingleAsync()).RedemptionCount);
            Assert.False(await db.Set<Domain.Orders.Order>().AnyAsync());
        });
    }

    [Fact]
    public async Task GetOrderQuote_ShouldNotNeedASignedInUser_WhenThereIsNoCoupon()
    {
        // Arrange
        (Product mouse, _) = await SeedAsync();

        using HttpClient client = _factory.CreateClient();

        // Act
        OrderQuoteResponse quote = await QuoteAsync(client, "Bangladesh", couponCode: null, (mouse.Id.Value, 1));

        // Assert
        Assert.Equal(133.75m, quote.Total);
        Assert.Equal(0m, quote.Discount);
    }

    [Theory]
    [InlineData("SAVE10")]
    [InlineData("NOSUCHCODE")]
    [InlineData("")]
    public async Task GetOrderQuote_ShouldReturnUnauthorized_WhenACouponIsSentWithoutSigningIn(string couponCode)
    {
        // Arrange
        (Product mouse, _) = await SeedAsync(CouponData.Create());

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await PostAsync(client, "Bangladesh", couponCode, (mouse.Id.Value, 1));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Request.Unauthenticated", problem.Extensions["code"]?.ToString());
    }

    [Theory]
    [InlineData("NOSUCHCODE")]
    [InlineData("not a code!")]
    [InlineData("")]
    public async Task GetOrderQuote_ShouldListEachProblemAndTotalTheGoodLines(string couponCode)
    {
        // Arrange
        (Product mouse, Product keyboard) = await SeedAsync();
        var unknown = Guid.CreateVersion7();

        // Act: the International market, where only the mouse has a price.
        OrderQuoteResponse quote = await QuoteAsync(_factory.Client, "International", couponCode, (unknown, 1), (keyboard.Id.Value, 1), (mouse.Id.Value, 1));

        // Assert
        Assert.Equal(
            [("NotFound", unknown), ("NotSoldInMarket", keyboard.Id.Value), ("CouponInvalid", null)],
            quote.Problems.Select(problem => (problem.Code, problem.ProductId)));
        Assert.Equal(2m, quote.Subtotal);
        Assert.Equal(22m, quote.Total);
        Assert.Equal("USD", quote.Currency);
        Assert.Null(quote.Lines[0].Name);
        Assert.Null(quote.Lines[0].UnitPrice);
        Assert.Null(quote.Lines[0].Stock);
        Assert.Equal("Keyboard", quote.Lines[1].Name);
        Assert.Null(quote.Lines[1].LineTotal);
    }

    [Fact]
    public async Task GetOrderQuote_ShouldReportInsufficientStockOnce_WhenTheSameProductTwiceIsAboveTheStock()
    {
        // Arrange
        (Product mouse, _) = await SeedAsync();

        // Act
        OrderQuoteResponse quote = await QuoteAsync(_factory.Client, "Bangladesh", couponCode: null, (mouse.Id.Value, 6), (mouse.Id.Value, 5));

        // Assert
        Assert.Equal(11, Assert.Single(quote.Lines).Quantity);
        Assert.Equal("InsufficientStock", Assert.Single(quote.Problems).Code);
        Assert.Equal(0m, quote.Total);
    }

    [Fact]
    public async Task GetOrderQuote_ShouldReturnBadRequest_WhenThereAreNoItems()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        HttpResponseMessage response = await PostAsync(_factory.Client, "Bangladesh", couponCode: null);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // A mouse at 33.75 BDT or 2 USD and a keyboard at 33.25 BDT only, 10 of each.
    private async Task<(Product Mouse, Product Keyboard)> SeedAsync(Coupon? coupon = null)
    {
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product mouse = ProductData.CreateProductWithPrices(category.Id, 33.75m, 2m, "Mouse");
        Product keyboard = ProductData.CreateProductWithPrices(category.Id, 33.25m, null, "Keyboard");

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.AddRange(category, mouse, keyboard);

            if (coupon is not null)
            {
                db.Add(coupon);
            }

            await db.SaveChangesAsync();
        });

        return (mouse, keyboard);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string market, string? couponCode, params (Guid ProductId, int Quantity)[] items)
    {
        var request = new GetOrderQuoteRequest(market, [.. items.Select(item => new GetOrderQuoteItemRequest(item.ProductId, item.Quantity))], couponCode);

        return client.PostAsJsonAsync("/api/v1/orders/quote", request, TestContext.Current.CancellationToken);
    }

    private static async Task<OrderQuoteResponse> QuoteAsync(HttpClient client, string market, string? couponCode, params (Guid ProductId, int Quantity)[] items)
    {
        HttpResponseMessage response = await PostAsync(client, market, couponCode, items);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        OrderQuoteResponse? quote = await response.Content.ReadFromJsonAsync<OrderQuoteResponse>(TestContext.Current.CancellationToken);

        Assert.NotNull(quote);

        return quote;
    }
}
