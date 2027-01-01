using System.Net;
using System.Net.Http.Json;
using Ecommerce.Application.Orders;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Users;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Orders;

// GET /api/v1/admin/orders.
public sealed class SearchOrdersAsAdminTests
{
    private readonly IntegrationTestFactory _factory;

    public SearchOrdersAsAdminTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SearchOrders_ShouldReturnEveryCustomersOrdersNewestFirstWithTheIdBreakingTies()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        List<Guid> ids = await SeedOrdersAsync(4);

        // The first one placed is the newest, and the other three were placed at the same moment.
        await SetCreatedAsync(ids[0], new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        foreach (Guid id in ids.Skip(1))
        {
            await SetCreatedAsync(id, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }

        // PostgreSQL orders a uuid by its bytes, as the text form does.
        List<Guid> expected = [ids[0], .. ids.Skip(1).OrderBy(id => id.ToString(), StringComparer.Ordinal)];

        using HttpClient admin = _factory.CreateAdminClient();

        // Act
        PagedResponse<OrderResponse> first = await SearchAsync(admin, "page=1&pageSize=3");
        PagedResponse<OrderResponse> second = await SearchAsync(admin, "page=2&pageSize=3");

        // Assert
        Assert.Equal(expected, first.Items.Concat(second.Items).Select(order => order.Id));
        Assert.Equal(4, second.TotalCount);
        Assert.True(first.HasNextPage);
        Assert.False(second.HasNextPage);
        Assert.Equal(4, first.Items.Concat(second.Items).Select(order => order.UserId).Distinct().Count());
        Assert.All(first.Items, order => Assert.Single(order.OrderItems));
    }

    // Of the four orders: 0 is placed, 1 is paid, 2 needs attention, 3 is paid, packed and needs attention.
    [Theory]
    [InlineData("", new[] { 0, 1, 2, 3 })]
    [InlineData("status=placed", new[] { 0, 1, 2 })]
    [InlineData("status=Packed", new[] { 3 })]
    [InlineData("paid=true", new[] { 1, 3 })]
    [InlineData("paid=false", new[] { 0, 2 })]
    [InlineData("needsAttention=true", new[] { 2, 3 })]
    [InlineData("needsAttention=false", new[] { 0, 1 })]
    [InlineData("status=Placed&paid=false&needsAttention=true", new[] { 2 })]
    [InlineData("status=Packed&paid=true&needsAttention=true", new[] { 3 })]
    [InlineData("status=Packed&paid=false&needsAttention=true", new int[0])]
    public async Task SearchOrders_ShouldReturnTheMatchingOrdersAndTheirCount_WhenFiltered(string filters, int[] expected)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        List<Guid> ids = await SeedOrdersAsync(4);

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();

            // Nothing records an online payment yet, so these states are written here. Order 2 has two payments
            // that need attention and still counts once; order 1's failed attempt doesn't count.
            await db.Database.ExecuteSqlAsync($"UPDATE orders SET paid_on_utc = '2026-01-01Z' WHERE id IN ({ids[1]}, {ids[3]})");
            await db.Database.ExecuteSqlAsync($"UPDATE orders SET status = 6 WHERE id = {ids[3]}");
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO payments (id, order_id, method, status, attention_reason, amount, currency, created_on_utc)
                VALUES (uuidv7(), {ids[1]}, 2, 3, NULL, 200, 'BDT', '2026-01-01Z'),
                       (uuidv7(), {ids[2]}, 2, 5, 4, 200, 'BDT', '2026-01-01Z'),
                       (uuidv7(), {ids[2]}, 2, 5, 3, 200, 'BDT', '2026-01-02Z'),
                       (uuidv7(), {ids[3]}, 2, 5, 2, 200, 'BDT', '2026-01-01Z')
                """);
        });

        using HttpClient admin = _factory.CreateAdminClient();

        // Act
        PagedResponse<OrderResponse> page = await SearchAsync(admin, filters);
        PagedResponse<OrderResponse> firstOfThem = await SearchAsync(admin, $"{filters}&pageSize=1");

        // Assert
        Assert.Equal(expected.Select(index => ids[index]).Order(), page.Items.Select(order => order.Id).Order());
        Assert.Equal(expected.Length, page.TotalCount);
        Assert.Equal(expected.Length, firstOfThem.TotalCount);
    }

    [Fact]
    public async Task SearchOrders_ShouldRunTheSameQueries_WhateverTheNumberOfOrders()
    {
        // Arrange
        var reads = new CountingReads();
        await using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(reads))));

        // Starting a host seeds development data into an empty database: start it, then reset.
        factory.CreateClient().Dispose();
        await _factory.ResetDatabaseAsync();
        await SeedOrdersAsync(3);

        using HttpClient admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Add("Authorization", TestAuthenticationHandler.AuthenticationScheme);
        admin.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, "Admin");

        // Act
        reads.Reset();
        PagedResponse<OrderResponse> one = await SearchAsync(admin, "pageSize=1");
        int forOne = reads.Count;

        reads.Reset();
        PagedResponse<OrderResponse> three = await SearchAsync(admin, "pageSize=3");
        int forThree = reads.Count;

        // Assert: the count, the orders with their items and products, and the payments.
        Assert.Single(one.Items);
        Assert.Equal(3, three.Items.Count);
        Assert.Equal(3, forOne);
        Assert.Equal(3, forThree);
    }

    [Theory]
    [InlineData("status=foo")]
    [InlineData("paid=maybe")]
    [InlineData("needsAttention=maybe")]
    [InlineData("page=0")]
    [InlineData("pageSize=101")]
    public async Task SearchOrders_ShouldReturnBadRequest_WhenTheSearchIsInvalid(string queryString)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient admin = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await admin.GetAsync($"/api/v1/admin/orders?{queryString}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SearchOrders_ShouldReturnForbidden_WhenTheUserIsACustomer()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClientForUser(Guid.CreateVersion7());

        // Act
        HttpResponseMessage response = await client.GetAsync("/api/v1/admin/orders", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task SearchOrders_ShouldReturnUnauthorized_WhenNotSignedIn()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync("/api/v1/admin/orders", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<PagedResponse<OrderResponse>> SearchAsync(HttpClient admin, string queryString)
    {
        return (await admin.GetFromJsonAsync<PagedResponse<OrderResponse>>($"/api/v1/admin/orders?{queryString}", TestContext.Current.CancellationToken))!;
    }

    // One cash order each for that many customers, in the order they were placed.
    private async Task<List<Guid>> SeedOrdersAsync(int count)
    {
        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, "BDT");
        List<User> users = [.. Enumerable.Range(0, count).Select(index => UserData.Create(email: $"customer{index}@example.com"))];

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.AddRange(category, keyboard);
            db.AddRange(users);
            await db.SaveChangesAsync();
        });

        List<Guid> ids = [];

        foreach (User user in users)
        {
            using HttpClient client = _factory.CreateClientForUser(user.Id.Value);
            ids.Add(await OrderData.PlaceAsync(client, keyboard, 1));
        }

        return ids;
    }

    private Task<int> SetCreatedAsync(Guid orderId, DateTime createdOnUtc)
    {
        return _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Database
            .ExecuteSqlAsync($"UPDATE orders SET created_on_utc = {createdOnUtc} WHERE id = {orderId}"));
    }
}
