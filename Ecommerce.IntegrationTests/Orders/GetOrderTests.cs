using System.Net;
using System.Net.Http.Json;
using Ecommerce.Application.Orders;
using Ecommerce.Domain.Orders;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.IntegrationTests.Orders;

// GET /api/v1/orders/{id}.
public sealed class GetOrderTests
{
    private readonly IntegrationTestFactory _factory;

    public GetOrderTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetOrder_ShouldReturnTheOrderAsTheListDoes_WhenItIsTheUsersOwn()
    {
        // Arrange
        PlacedOrder order = await PlacedOrder.CreateAsync(_factory);

        using HttpClient client = _factory.CreateClientForUser(order.Customer.Id.Value);

        // Act
        HttpResponseMessage response = await client.GetAsync($"/api/v1/orders/{order.Id}", TestContext.Current.CancellationToken);
        PagedResponse<OrderResponse>? page = await client.GetFromJsonAsync<PagedResponse<OrderResponse>>("/api/v1/orders", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        OrderResponse single = (await response.Content.ReadFromJsonAsync<OrderResponse>(TestContext.Current.CancellationToken))!;
        Assert.Equal(order.Id, single.Id);
        Assert.Equal(order.Customer.Id.Value, single.UserId);
        Assert.Equal(3, Assert.Single(single.OrderItems).Quantity);
        Assert.Equivalent(Assert.Single(page!.Items), single, strict: true);
    }

    [Fact]
    public async Task GetOrder_ShouldReturnTheOrder_WhenAnAdminAsksForACustomersOrder()
    {
        // Arrange
        PlacedOrder order = await PlacedOrder.CreateAsync(_factory);

        using HttpClient admin = _factory.CreateAdminClient();

        // Act
        OrderResponse? response = await admin.GetFromJsonAsync<OrderResponse>($"/api/v1/orders/{order.Id}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(order.Id, response!.Id);
        Assert.Equal(order.Customer.Id.Value, response.UserId);
    }

    [Fact]
    public async Task GetOrder_ShouldReturnANullAddress_WhenTheOrderHasNone()
    {
        // Arrange
        PlacedOrder order = await PlacedOrder.CreateAsync(_factory);

        // An order from before orders had a market and an address.
        await PlacedOrder.UpdateAsync(
            _factory,
            """
            UPDATE orders
            SET market = NULL, shipping_address_full_name = NULL, shipping_address_phone = NULL, shipping_address_line1 = NULL,
                shipping_address_line2 = NULL, shipping_address_city = NULL, shipping_address_postal_code = NULL,
                shipping_address_country = NULL
            """);

        using HttpClient client = _factory.CreateClientForUser(order.Customer.Id.Value);

        // Act
        OrderResponse? response = await client.GetFromJsonAsync<OrderResponse>($"/api/v1/orders/{order.Id}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(response!.Address);
        Assert.Equal("Bangladesh", response.Market);
    }

    [Fact]
    public async Task GetOrder_ShouldAnswerTheSameNotFound_WhenTheOrderIsAnotherUsersOrDoesNotExist()
    {
        // Arrange
        PlacedOrder order = await PlacedOrder.CreateAsync(_factory);

        using HttpClient stranger = _factory.CreateClientForUser(Guid.CreateVersion7());

        // Act
        HttpResponseMessage another = await stranger.GetAsync($"/api/v1/orders/{order.Id}", TestContext.Current.CancellationToken);
        HttpResponseMessage missing = await stranger.GetAsync($"/api/v1/orders/{Guid.CreateVersion7()}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, another.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        ProblemDetails anotherProblem = (await another.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken))!;
        ProblemDetails missingProblem = (await missing.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken))!;
        Assert.Equal(OrderErrors.NotFound.Name, anotherProblem.Extensions["code"]?.ToString());
        Assert.Equivalent(missingProblem, anotherProblem, strict: true);
    }

    [Fact]
    public async Task GetOrder_ShouldReturnBadRequest_WhenTheIdIsEmpty()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        HttpResponseMessage response = await _factory.Client.GetAsync($"/api/v1/orders/{Guid.Empty}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetOrder_ShouldReturnUnauthorized_WhenNotSignedIn()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync($"/api/v1/orders/{Guid.CreateVersion7()}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
