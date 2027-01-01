using System.Net;
using System.Net.Http.Json;
using Ecommerce.API.Controllers.Orders;
using Ecommerce.Application.Orders;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Users;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Orders;

public sealed class SearchOrdersTests
{
    private readonly IntegrationTestFactory _factory;

    public SearchOrdersTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SearchOrders_ShouldReturnOnlyTheUsersOwnOrdersWithThePricePaid()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        User owner = UserData.Create();
        User otherUser = UserData.Create(email: "other@example.com");
        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, "BDT");

        await SeedAsync(owner, otherUser, category, keyboard);

        using HttpClient ownerClient = _factory.CreateClientForUser(owner.Id.Value);
        using HttpClient otherClient = _factory.CreateClientForUser(otherUser.Id.Value);

        await OrderData.PlaceAsync(ownerClient, keyboard, 1);
        await OrderData.PlaceAsync(otherClient, keyboard, 1);

        // The price changes after the orders were placed.
        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            Product product = await db.Set<Product>().FirstAsync(p => p.Id == keyboard.Id);
            Product.Update(product, product.Name, product.Description, ProductPrices.Create(150m, null).Value, [], product.Quantity, product.Quantity, product.CategoryId, DateTime.UtcNow);
            await db.SaveChangesAsync();
        });

        // Act
        PagedResponse<OrderResponse>? page = await ownerClient.GetFromJsonAsync<PagedResponse<OrderResponse>>("/api/v1/orders", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        OrderResponse order = Assert.Single(page!.Items);
        Assert.Equal(owner.Id.Value, order.UserId);
        Assert.Equal(100m, Assert.Single(order.OrderItems).PriceAmount);
    }

    [Fact]
    public async Task SearchOrders_ShouldReturnHowAndWhereEachOrderGoes()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        User user = UserData.Create();
        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, "BDT");

        await SeedAsync(user, category, keyboard);

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        var address = new PlaceOrderAddressRequest("Ayesha Rahman", "01700000000", "12 Lake Road", "Dhaka", "BD", "Flat 3", "1205");
        HttpResponseMessage placed = await client.PostAsJsonAsync(
            "/api/v1/orders", OrderData.Request(200m, (keyboard.Id.Value, 1)) with { Address = address }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);

        // Act
        OrderResponse order = await SingleListedOrderAsync(client);

        // An order from before orders had an address: no market and no address.
        await _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlRawAsync(
            """
            UPDATE orders
            SET market = NULL, shipping_address_full_name = NULL, shipping_address_phone = NULL, shipping_address_line1 = NULL,
                shipping_address_line2 = NULL, shipping_address_city = NULL, shipping_address_postal_code = NULL,
                shipping_address_country = NULL
            """));

        OrderResponse old = await SingleListedOrderAsync(client);

        // Assert
        Assert.Equal("Bangladesh", order.Market);
        Assert.Equal("CashOnDelivery", order.PaymentMethod);
        Assert.Equal(100m, order.DeliveryFee);
        Assert.NotNull(order.Address);
        Assert.Equal("Ayesha Rahman", order.Address.FullName);
        Assert.Equal("01700000000", order.Address.Phone);
        Assert.Equal("12 Lake Road", order.Address.Line1);
        Assert.Equal("Flat 3", order.Address.Line2);
        Assert.Equal("Dhaka", order.Address.City);
        Assert.Equal("1205", order.Address.PostalCode);
        Assert.Equal("BD", order.Address.Country);

        Assert.Null(old.Address);
        Assert.Equal("Bangladesh", old.Market);
    }

    [Fact]
    public async Task SearchOrders_ShouldReturnEachOrdersOwnPaymentsOldestFirst()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        User user = UserData.Create();
        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, "BDT");

        await SeedAsync(user, category, keyboard);

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        Guid attempted = await OrderData.PlaceAsync(client, keyboard, 1);
        Guid untouched = await OrderData.PlaceAsync(client, keyboard, 1);

        // Nothing records an online payment yet, so two attempts are written here: the later one first.
        await _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync(
            $"""
            INSERT INTO payments (id, order_id, method, status, attention_reason, amount, currency, created_on_utc)
            VALUES (uuidv7(), {attempted}, 2, 5, 4, 200, 'BDT', '2026-01-02Z'),
                   (uuidv7(), {attempted}, 2, 3, NULL, 200, 'BDT', '2026-01-01Z')
            """));

        // Act
        PagedResponse<OrderResponse>? page = await client.GetFromJsonAsync<PagedResponse<OrderResponse>>("/api/v1/orders", TestContext.Current.CancellationToken);

        // Assert
        List<OrderPaymentResponse> payments = page!.Items.Single(order => order.Id == attempted).Payments;
        Assert.Equal(["Failed", "NeedsAttention"], payments.Select(payment => payment.Status));
        // Why the shop looks at a payment is for admins.
        Assert.Equal([null, null], payments.Select(payment => payment.Reason));
        Assert.Empty(page.Items.Single(order => order.Id == untouched).Payments);
    }

    private static async Task<OrderResponse> SingleListedOrderAsync(HttpClient client)
    {
        PagedResponse<OrderResponse>? page = await client.GetFromJsonAsync<PagedResponse<OrderResponse>>("/api/v1/orders", TestContext.Current.CancellationToken);

        return Assert.Single(page!.Items);
    }

    [Fact]
    public async Task SearchOrders_ShouldReturnTheRequestedPageSortedByTotalPrice()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        User user = UserData.Create();
        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, "BDT");

        await SeedAsync(user, category, keyboard);

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        await OrderData.PlaceAsync(client, keyboard, 2);
        await OrderData.PlaceAsync(client, keyboard, 1);
        await OrderData.PlaceAsync(client, keyboard, 3);

        // Act
        PagedResponse<OrderResponse>? page = await client.GetFromJsonAsync<PagedResponse<OrderResponse>>(
            "/api/v1/orders?sortColumn=TotalPrice&sortOrder=asc&page=1&pageSize=2", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([200m, 300m], page!.Items.Select(order => order.TotalPriceAmount));
        Assert.Equal(3, page.TotalCount);
        Assert.True(page.HasNextPage);
    }

    [Fact]
    public async Task SearchOrders_ShouldFilterByStatus()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        User user = UserData.Create();
        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, "BDT");

        await SeedAsync(user, category, keyboard);

        using HttpClient client = _factory.CreateClientForUser(user.Id.Value);

        Guid cancelledOrderId = await OrderData.PlaceAsync(client, keyboard, 1);
        await OrderData.PlaceAsync(client, keyboard, 1);
        await client.PostAsync($"/api/v1/orders/{cancelledOrderId}/cancel", null, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        PagedResponse<OrderResponse>? page = await client.GetFromJsonAsync<PagedResponse<OrderResponse>>("/api/v1/orders?status=cancelled", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        OrderResponse order = Assert.Single(page!.Items);
        Assert.Equal(cancelledOrderId, order.Id);
        Assert.Equal("Cancelled", order.Status);
    }

    [Theory]
    [InlineData("sortColumn=UserId")]
    [InlineData("status=Paid")]
    [InlineData("pageSize=101")]
    [InlineData("from=2026-02-01T00:00:00Z&to=2026-01-01T00:00:00Z")]
    public async Task SearchOrders_ShouldReturnBadRequest_WhenTheSearchIsInvalid(string queryString)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClientForUser(Guid.NewGuid());

        // Act
        HttpResponseMessage response = await client.GetAsync($"/api/v1/orders?{queryString}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private Task SeedAsync(params object[] entities)
    {
        return _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();

            db.AddRange(entities);

            await db.SaveChangesAsync();
        });
    }
}
