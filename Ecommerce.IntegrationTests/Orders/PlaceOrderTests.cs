using System.Net;
using System.Net.Http.Json;
using System.Text;
using Ecommerce.API.Controllers.Orders;
using Ecommerce.API.Infrastructure;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Users;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ecommerce.IntegrationTests.Orders;

public sealed class PlaceOrderTests
{
    private readonly IntegrationTestFactory _factory;

    public PlaceOrderTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PlaceOrder_ShouldSaveTheAddressTheFeeAndTheTotal_WhenItIsACashOrderInBangladesh()
    {
        // Arrange
        (User user, Product keyboard, Product mouse) = await SeedAsync();
        PlaceOrderRequest request = OrderData.Request(375m, (keyboard.Id.Value, 2), (mouse.Id.Value, 3));

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act
        HttpResponseMessage response = await PostAsync(client, request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Order order = await SingleOrderAsync();

        Assert.Equal(user.Id, order.UserId);
        Assert.Equal(new Money(375m, Currency.Bdt), order.TotalPrice);
        Assert.Equal(100m, order.DeliveryFee);
        Assert.Equal(Market.Bangladesh, order.Market);
        Assert.Equal(PaymentMethod.CashOnDelivery, order.PaymentMethod);
        Assert.Equal("Ayesha Rahman", order.ShippingAddress!.FullName);
        Assert.Equal("12 Lake Road", order.ShippingAddress.Line1);
        Assert.Null(order.ShippingAddress.Line2);
        Assert.Equal("BD", order.ShippingAddress.Country);
        Assert.Equal(2, order.OrderItems.Count);
        Assert.Null(order.UpdatedOnUtc);
        Assert.Equal(8, await StockAsync(keyboard.Id));
        Assert.Equal(7, await StockAsync(mouse.Id));
    }

    [Fact]
    public async Task PlaceOrder_ShouldSendConfirmationEmail_WhenOrderIsPlaced()
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync();

        // Seeding the user raised its own welcome email.
        _factory.Emails.Clear();

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act
        HttpResponseMessage response = await PostAsync(client, OrderData.Request(300m, (keyboard.Id.Value, 2)));

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        SentEmail email = Assert.Single(_factory.Emails.Sent);
        Assert.Equal(user.Email.Value, email.To);
        Assert.Equal("Your order is placed", email.Subject);
        Assert.Contains("300.00 BDT", email.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(100, 100)]
    [InlineData(0, 0)]
    public async Task PlaceOrder_ShouldLeaveOnlyTheFee_WhenTheCouponTakesEverything(int fee, int total)
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync(CouponData.Create(percentOff: 100));
        await using WebApplicationFactory<Program> factory = WithFee(fee);
        using HttpClient client = AsUser(factory, user);

        // Act
        HttpResponseMessage response = await PostAsync(client, OrderData.Request(total, (keyboard.Id.Value, 1)) with { CouponCode = "SAVE10" });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Order order = await SingleOrderAsync();
        Assert.Equal(total, order.TotalPrice.Amount);
        Assert.Equal(100m, order.Discount.Amount);
    }

    [Fact]
    public async Task PlaceOrder_ShouldApplyTheDiscountAndCountTheRedemption_WhenTheCouponIsValid()
    {
        // Arrange
        Coupon coupon = CouponData.Create(percentOff: 10);
        (User user, Product keyboard, _) = await SeedAsync(coupon);

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act: lower case on purpose, codes are matched in upper case.
        HttpResponseMessage response = await PostAsync(client, OrderData.Request(280m, (keyboard.Id.Value, 2)) with { CouponCode = "save10" });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Order order = await SingleOrderAsync();

        Assert.Equal(20m, order.Discount.Amount);
        Assert.Equal(280m, order.TotalPrice.Amount);
        Assert.Equal(coupon.Id, order.CouponId);
        Assert.Equal(1, await RedemptionsAsync());
    }

    [Theory]
    [InlineData("price")]
    [InlineData("coupon")]
    [InlineData("fee")]
    public async Task PlaceOrder_ShouldReturnTotalChangedAndChangeNothing_WhenTheAmountsMovedAfterTheQuote(string moved)
    {
        // Arrange: the customer was shown 2 x 100 - 10% + 100 = 280.
        (User user, Product keyboard, _) = await SeedAsync(CouponData.Create(percentOff: 10));
        await using WebApplicationFactory<Program> factory = WithFee(moved == "fee" ? 120 : 100);
        using HttpClient client = AsUser(factory, user);

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();

            if (moved == "price")
            {
                await db.Database.ExecuteSqlAsync($"UPDATE products SET price_bdt = 110 WHERE id = {keyboard.Id.Value}");
            }
            else if (moved == "coupon")
            {
                await db.Database.ExecuteSqlRawAsync("UPDATE coupons SET percent_off = 5");
            }
        });

        // Act
        HttpResponseMessage response = await PostAsync(client, OrderData.Request(280m, (keyboard.Id.Value, 2)) with { CouponCode = "SAVE10" });

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Order.TotalChanged");
        await AssertNothingPlacedAsync(keyboard.Id);
        Assert.Equal(0, await RedemptionsAsync());
    }

    [Theory]
    [InlineData("Bangladesh", "Online", "BD")]
    [InlineData("International", "CashOnDelivery", "US")]
    [InlineData("International", "Online", "US")]
    public async Task PlaceOrder_ShouldReturnBadRequest_WhenTheMarketDoesNotOfferThePaymentMethod(string market, string paymentMethod, string country)
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync();
        PlaceOrderRequest request = OrderData.Request(200m, (keyboard.Id.Value, 1)) with
        {
            Market = market,
            PaymentMethod = paymentMethod,
            Address = OrderData.Address with { Country = country },
        };

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act
        HttpResponseMessage response = await PostAsync(client, request);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Order.PaymentMethodNotAvailable");
        await AssertNothingPlacedAsync(keyboard.Id);
    }

    [Fact]
    public async Task PlaceOrder_ShouldReturnBadRequest_WhenTheCountryIsOutsideTheMarket()
    {
        // Arrange: the product doesn't exist, and the address is still what gets reported.
        (User user, _, _) = await SeedAsync();
        PlaceOrderRequest request = OrderData.Request(200m, (Guid.CreateVersion7(), 1)) with { Address = OrderData.Address with { Country = "US" } };

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act
        HttpResponseMessage response = await PostAsync(client, request);

        // Assert
        ApiProblemDetails problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Validation.General");
        Assert.Equal(["Address.Country"], problem.Errors!.Select(error => error.Code));
    }

    [Theory]
    [InlineData("usdOnly")]
    [InlineData("unpriced")]
    public async Task PlaceOrder_ShouldReturnBadRequestAndKeepStock_WhenAProductIsNotSoldInTheMarket(string kind)
    {
        // Arrange
        (User user, Product keyboard, Product mouse) = await SeedAsync();

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();

            if (kind == "unpriced")
            {
                await ProductData.ClearNewPricesAsync(db, mouse.Id);
            }
            else
            {
                await db.Database.ExecuteSqlAsync($"UPDATE products SET price_bdt = NULL, price_usd = 2 WHERE id = {mouse.Id.Value}");
            }
        });

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act
        HttpResponseMessage response = await PostAsync(client, OrderData.Request(225m, (keyboard.Id.Value, 1), (mouse.Id.Value, 1)));

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Product.NotSoldInMarket");
        await AssertNothingPlacedAsync(keyboard.Id);
        Assert.Equal(10, await StockAsync(mouse.Id));
    }

    [Fact]
    public async Task PlaceOrder_ShouldReturnNotFound_WhenProductDoesNotExist()
    {
        // Arrange
        (User user, _, _) = await SeedAsync();

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act
        HttpResponseMessage response = await PostAsync(client, OrderData.Request(100m, (Guid.CreateVersion7(), 1)));

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Product.NotFound");
    }

    [Fact]
    public async Task PlaceOrder_ShouldReturnConflictAndKeepStock_WhenTheSameProductTwiceIsAboveTheStock()
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync();
        _factory.Emails.Clear();

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act
        HttpResponseMessage response = await PostAsync(client, OrderData.Request(1200m, (keyboard.Id.Value, 6), (keyboard.Id.Value, 5)));

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Product.InsufficientStock");
        await AssertNothingPlacedAsync(keyboard.Id);
        Assert.Empty(_factory.Emails.Sent);
    }

    [Fact]
    public async Task PlaceOrder_ShouldPlaceOneOrder_WhenTwoCustomersOrderTheLastItem()
    {
        // Arrange
        (User first, Product keyboard, _) = await SeedAsync();
        User second = UserData.Create(email: "second@example.com");
        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(second);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlAsync($"UPDATE products SET quantity = 1 WHERE id = {keyboard.Id.Value}");
        });

        using HttpClient firstClient = _factory.CreateClientForUser(first.Id.Value);
        using HttpClient secondClient = _factory.CreateClientForUser(second.Id.Value);
        PlaceOrderRequest request = OrderData.Request(200m, (keyboard.Id.Value, 1));

        // Act
        HttpResponseMessage[] responses = await Task.WhenAll(PostAsync(firstClient, request), PostAsync(secondClient, request));

        // Assert: the loser gets 409 whether it read the stock before or after the winner saved.
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], responses.Select(response => response.StatusCode).Order());
        Assert.Equal(0, await StockAsync(keyboard.Id));
        await SingleOrderAsync();
    }

    [Theory]
    [InlineData("SAVE10", -1, HttpStatusCode.BadRequest, "Coupon.Expired")]
    [InlineData("NOPE10", 30, HttpStatusCode.NotFound, "Coupon.NotFound")]
    public async Task PlaceOrder_ShouldReturnTheCouponsReason_WhenItCannotBeUsed(string code, int expiresInDays, HttpStatusCode status, string error)
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync(CouponData.Create(expiresOnUtc: DateTime.UtcNow.AddDays(expiresInDays)));

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act
        HttpResponseMessage response = await PostAsync(client, OrderData.Request(280m, (keyboard.Id.Value, 2)) with { CouponCode = code });

        // Assert
        await AssertProblemAsync(response, status, error);
        await AssertNothingPlacedAsync(keyboard.Id);
    }

    [Fact]
    public async Task PlaceOrder_ShouldReturnConflict_WhenTheCouponIsUsedUp()
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync(CouponData.Create(maxRedemptions: 1));
        PlaceOrderRequest request = OrderData.Request(190m, (keyboard.Id.Value, 1)) with { CouponCode = "SAVE10" };

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        Assert.Equal(HttpStatusCode.Created, (await PostAsync(client, request)).StatusCode);

        // Act: another order, so with its own id.
        HttpResponseMessage response = await PostAsync(client, request with { ClientOrderId = Guid.CreateVersion7() });

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Coupon.UsageLimitReached");
    }

    [Fact]
    public async Task PlaceOrder_ShouldCreateTheOrder_WhenTheOldColumnsAreNull()
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync();
        await _factory.ExecuteScopeAsync(sp =>
            ProductData.ClearOldPricesAsync(sp.GetRequiredService<ApplicationDbContext>(), keyboard.Id));

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act
        await OrderData.PlaceAsync(client, keyboard, 2);

        // Assert
        Assert.Equal(new Money(300m, Currency.Bdt), (await SingleOrderAsync()).TotalPrice);
    }

    [Theory]
    [InlineData("\"items\":[]", "Items")]
    [InlineData("\"items\":[null]", "Items[0]")]
    [InlineData("\"items\":[{\"productId\":\"3fa85f64-5717-4562-b3fc-2c963f66afa6\",\"quantity\":0}]", "Items[0].Quantity")]
    public async Task PlaceOrder_ShouldReturnBadRequest_WhenTheItemsAreInvalid(string items, string field)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        HttpResponseMessage response = await PostJsonAsync(Body(items, "\"expectedTotal\":100"));

        // Assert
        ApiProblemDetails problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Validation.General");
        Assert.Equal([field], problem.Errors!.Select(error => error.Code));
    }

    [Fact]
    public async Task PlaceOrder_ShouldReturnBadRequest_WhenTheExpectedTotalIsLeftOut()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        HttpResponseMessage response = await PostJsonAsync(
            Body("\"items\":[{\"productId\":\"3fa85f64-5717-4562-b3fc-2c963f66afa6\",\"quantity\":1}]", "\"couponCode\":null"));

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Validation.General");
    }

    [Fact]
    public async Task PlaceOrder_ShouldNeverLogTheAddress()
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync();
        using var logs = new CapturingLoggerProvider();
        await using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder => builder.ConfigureLogging(logging =>
        {
            logging.AddProvider(logs);
            logging.AddFilter<CapturingLoggerProvider>(null, LogLevel.Trace);
        }));
        using HttpClient client = AsUser(factory, user);
        var address = new PlaceOrderAddressRequest("Secret Name", "01999999999", "99 Hidden Street", "Hiddenville", "BD", "Secret flat", "9999");
        PlaceOrderRequest request = OrderData.Request(200m, (keyboard.Id.Value, 1)) with { Address = address };

        // Act: refused by the validator, refused by the domain, refused by the database, then placed.
        await PostAsync(client, request with { Address = address with { Phone = new string('9', 30) } });
        await PostAsync(client, request with { ExpectedTotal = 1m });
        await _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlRawAsync(
            "ALTER TABLE orders ADD CONSTRAINT refuse_all CHECK (false) NOT VALID"));
        HttpResponseMessage failed = await PostAsync(client, request);
        await _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlRawAsync(
            "ALTER TABLE orders DROP CONSTRAINT refuse_all"));
        HttpResponseMessage placed = await PostAsync(client, request);

        // Assert
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        Assert.NotEmpty(logs.Entries);

        string everything = string.Join('\n', logs.Entries.Select(entry => entry.Message + entry.Exception));

        foreach (string secret in new[] { "Secret Name", "01999999999", "99999999999", "Hidden Street", "Hiddenville", "Secret flat" })
        {
            Assert.DoesNotContain(secret, everything, StringComparison.Ordinal);
        }
    }

    // A keyboard at 100 BDT and a mouse at 25 BDT, 10 of each. The delivery fee in Bangladesh is 100.
    private async Task<(User User, Product Keyboard, Product Mouse)> SeedAsync(Coupon? coupon = null)
    {
        await _factory.ResetDatabaseAsync();

        User user = UserData.Create();
        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, "BDT");
        Product mouse = ProductData.CreateProduct(category.Id, 25m, "BDT", "Mouse");

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.AddRange(user, category, keyboard, mouse);

            if (coupon is not null)
            {
                db.Add(coupon);
            }

            await db.SaveChangesAsync();
        });

        return (user, keyboard, mouse);
    }

    private WebApplicationFactory<Program> WithFee(int fee)
    {
        return _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Shop:DeliveryFees:Bangladesh", fee.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static HttpClient AsUser(WebApplicationFactory<Program> factory, User user)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", TestAuthenticationHandler.AuthenticationScheme);
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.UserIdHeaderName, user.Id.Value.ToString());

        return client;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, PlaceOrderRequest request)
    {
        return client.PostAsJsonAsync("/api/v1/orders", request, TestContext.Current.CancellationToken);
    }

    private static string Body(string items, string rest)
    {
        return "{\"clientOrderId\":\"0193a000-0000-7000-8000-00000000000a\",\"market\":\"Bangladesh\",\"paymentMethod\":\"CashOnDelivery\",\"address\":{\"fullName\":\"Ayesha\",\"phone\":\"0170\","
            + $"\"line1\":\"Road\",\"city\":\"Dhaka\",\"country\":\"BD\"}},{items},{rest}}}";
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string body)
    {
        using HttpClient client = _factory.CreateClientForUser(Guid.CreateVersion7());
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        return await client.PostAsync("/api/v1/orders", content, TestContext.Current.CancellationToken);
    }

    private static async Task<ApiProblemDetails> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);

        ApiProblemDetails? problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal(code, problem.Code);

        return problem;
    }

    private Task<Order> SingleOrderAsync()
    {
        return _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Order>().AsNoTracking().Include(o => o.OrderItems).SingleAsync());
    }

    private Task<int> StockAsync(ProductId id)
    {
        return _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().Where(p => p.Id == id).Select(p => p.Quantity).SingleAsync());
    }

    private Task<int> RedemptionsAsync()
    {
        return _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Coupon>().Select(c => c.RedemptionCount).SingleAsync());
    }

    private async Task AssertNothingPlacedAsync(ProductId keyboardId)
    {
        Assert.False(await _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Set<Order>().AnyAsync()));
        Assert.Equal(10, await StockAsync(keyboardId));
    }
}
