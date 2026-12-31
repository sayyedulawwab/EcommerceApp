using System.Net;
using System.Net.Http.Json;
using Ecommerce.API.Controllers;
using Ecommerce.API.Controllers.Orders;
using Ecommerce.API.Infrastructure;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Users;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Ecommerce.IntegrationTests.Orders;

// The same order sent again: a double click, a retry or a slow network.
public sealed class PlaceOrderAgainTests
{
    private readonly IntegrationTestFactory _factory;

    public PlaceOrderAgainTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PlaceOrder_ShouldReturnTheFirstOrder_WhenTheSameRequestIsSentAgain()
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync(coupon: CouponData.Create(maxRedemptions: 5));
        PlaceOrderRequest request = OrderData.Request(190m, (keyboard.Id.Value, 1)) with { CouponCode = "SAVE10" };
        _factory.Emails.Clear();

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act
        HttpResponseMessage first = await PostAsync(client, request);
        HttpResponseMessage second = await PostAsync(client, request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(await IdAsync(first), await IdAsync(second));
        Assert.Equal(1, await OrderCountAsync());
        Assert.Equal(9, await StockAsync(keyboard.Id));
        Assert.Equal(1, await RedemptionsAsync());
        Assert.Single(_factory.Emails.Sent);
    }

    [Fact]
    public async Task PlaceOrder_ShouldReturnTheFirstOrder_WhenThePriceAndTheStockHaveChangedSince()
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync();
        PlaceOrderRequest request = OrderData.Request(200m, (keyboard.Id.Value, 1));

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);
        HttpResponseMessage first = await PostAsync(client, request);

        await _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlRawAsync(
            "UPDATE products SET price_bdt = 500, quantity = 0"));

        // Act
        HttpResponseMessage second = await PostAsync(client, request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(await IdAsync(first), await IdAsync(second));
        Assert.Equal(1, await OrderCountAsync());
    }

    [Fact]
    public async Task PlaceOrder_ShouldPlaceOneOrder_WhenTheSameRequestArrivesFiveTimesAtOnce()
    {
        // Arrange: ten rounds, so that the requests overlap in different ways. The last round takes the last item.
        const int rounds = 10;
        (User user, Product keyboard, _) = await SeedAsync();
        _factory.Emails.Clear();

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        for (int round = 1; round <= rounds; round++)
        {
            PlaceOrderRequest request = OrderData.Request(200m, (keyboard.Id.Value, 1));

            // Act
            HttpResponseMessage[] responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => PostAsync(client, request)));

            // Assert
            Assert.Equal(
                [HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Created],
                responses.Select(response => response.StatusCode).Order());
            Assert.Single((await Task.WhenAll(responses.Select(IdAsync))).Distinct());
            Assert.Equal(round, await OrderCountAsync());
            Assert.Equal(10 - round, await StockAsync(keyboard.Id));
            Assert.Equal(round, _factory.Emails.Sent.Count);
        }
    }

    [Fact]
    public async Task PlaceOrder_ShouldPlaceTheOtherUsersOwnOrder_WhenTheClientOrderIdIsTheSame()
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync();
        User other = UserData.Create(email: "other@example.com");
        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(other);
            await db.SaveChangesAsync();
        });
        PlaceOrderRequest request = OrderData.Request(200m, (keyboard.Id.Value, 1));

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);
        using HttpClient otherClient = _factory.CreateClientForUser(other.Id.Value);
        HttpResponseMessage first = await PostAsync(client, request);

        // Act
        HttpResponseMessage second = await PostAsync(otherClient, request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.NotEqual(await IdAsync(first), await IdAsync(second));
        Assert.Equal(8, await StockAsync(keyboard.Id));
    }

    [Fact]
    public async Task PlaceOrder_ShouldReturnBadRequest_WhenTheClientOrderIdIsEmpty()
    {
        // Arrange
        (User user, Product keyboard, _) = await SeedAsync();

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        // Act
        HttpResponseMessage response = await PostAsync(client, OrderData.Request(200m, (keyboard.Id.Value, 1)) with { ClientOrderId = Guid.Empty });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        ApiProblemDetails? problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(TestContext.Current.CancellationToken);
        Assert.Equal(["ClientOrderId"], problem!.Errors!.Select(error => error.Code));
        Assert.Equal(0, await OrderCountAsync());
    }

    [Fact]
    public async Task PlaceOrder_ShouldReturnTheFirstOrder_WhenItsSaveBreaksTheUniqueIndex()
    {
        // Arrange: the other request orders the mouse under the same id, so no product is changed twice
        // and only the index can stop the second order.
        var saves = new RacingSaves();
        await using WebApplicationFactory<Program> racing = await StartAsync(saves);
        (User user, Product keyboard, Product mouse) = await SeedAsync();
        _factory.Emails.Clear();
        PlaceOrderRequest request = OrderData.Request(200m, (keyboard.Id.Value, 1));
        PlaceOrderRequest winning = request with { Items = [new PlaceOrderProductRequest(mouse.Id.Value, 1)], ExpectedTotal = 125m };

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);
        using HttpClient slowClient = AsUser(racing, user);
        List<HttpResponseMessage> winners = [];
        saves.BeforeSave = async () => winners.Add(await PostAsync(client, winning));

        // Act
        HttpResponseMessage response = await PostAsync(slowClient, request);

        // Assert
        DbUpdateException failure = Assert.IsType<DbUpdateException>(saves.Failure);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
        HttpResponseMessage winner = Assert.Single(winners);
        Assert.Equal(HttpStatusCode.Created, winner.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(await IdAsync(winner), await IdAsync(response));
        Assert.Equal(1, await OrderCountAsync());
        Assert.Equal(10, await StockAsync(keyboard.Id));
        Assert.Single(_factory.Emails.Sent);
    }

    [Fact]
    public async Task PlaceOrder_ShouldReturnTheFirstOrder_WhenItsSaveFindsTheProductChanged()
    {
        // Arrange: the product's row is written before the slow request saves, so its concurrency token stops it.
        // The same order is placed only then, so the index can't be what stopped it.
        var saves = new RacingSaves();
        var reads = new RacingReads { Table = "orders" };
        await using WebApplicationFactory<Program> racing = await StartAsync(saves, reads);
        (User user, Product keyboard, _) = await SeedAsync();
        _factory.Emails.Clear();
        PlaceOrderRequest request = OrderData.Request(200m, (keyboard.Id.Value, 1));

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);
        using HttpClient slowClient = AsUser(racing, user);
        List<HttpResponseMessage> winners = [];
        saves.BeforeSave = () => _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlRawAsync(
            "UPDATE products SET quantity = quantity"));
        // The next read of orders is the look for the first order, after the failed save has been rolled back.
        saves.OnFailedSave = () => reads.BeforeRead = async () => winners.Add(await PostAsync(client, request));

        // Act
        HttpResponseMessage response = await PostAsync(slowClient, request);

        // Assert
        DbUpdateConcurrencyException failure = Assert.IsType<DbUpdateConcurrencyException>(saves.Failure);
        Assert.Contains(failure.Entries, entry => entry.Entity is Product);
        HttpResponseMessage winner = Assert.Single(winners);
        Assert.Equal(HttpStatusCode.Created, winner.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(await IdAsync(winner), await IdAsync(response));
        Assert.Equal(1, await OrderCountAsync());
        Assert.Equal(9, await StockAsync(keyboard.Id));
        Assert.Single(_factory.Emails.Sent);
    }

    [Fact]
    public async Task PlaceOrder_ShouldReturnTheFirstOrder_WhenItTookTheLastItemBeforeTheStockWasRead()
    {
        // Arrange
        var reads = new RacingReads();
        await using WebApplicationFactory<Program> racing = await StartAsync(reads);
        (User user, Product keyboard, _) = await SeedAsync();
        await _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlRawAsync(
            "UPDATE products SET quantity = 1"));
        PlaceOrderRequest request = OrderData.Request(200m, (keyboard.Id.Value, 1));

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);
        using HttpClient slowClient = AsUser(racing, user);
        List<HttpResponseMessage> winners = [];
        reads.BeforeRead = async () => winners.Add(await PostAsync(client, request));

        // Act
        HttpResponseMessage response = await PostAsync(slowClient, request);

        // Assert
        HttpResponseMessage winner = Assert.Single(winners);
        Assert.Equal(HttpStatusCode.Created, winner.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(await IdAsync(winner), await IdAsync(response));
        Assert.Equal(1, await OrderCountAsync());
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

    // A second host whose requests can be made to lose.
    private async Task<WebApplicationFactory<Program>> StartAsync(params IInterceptor[] interceptors)
    {
        WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(interceptors))));

        // Starting a host seeds development data into an empty database: start it, then reset.
        factory.CreateClient().Dispose();
        await _factory.ResetDatabaseAsync();

        return factory;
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

    private static async Task<Guid> IdAsync(HttpResponseMessage response)
    {
        return (await response.Content.ReadFromJsonAsync<IdResponse>(TestContext.Current.CancellationToken))!.Id;
    }

    private Task<int> OrderCountAsync()
    {
        return _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Set<Order>().CountAsync());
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
}
