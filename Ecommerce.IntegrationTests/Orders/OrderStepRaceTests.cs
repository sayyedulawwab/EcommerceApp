using System.Net;
using System.Net.Http.Json;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Domain.Orders;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Orders;

// Two changes to one order at the same moment. The slow request has read the order when the fast one runs
// from start to end, so the slow one saves over an order that has changed.
public sealed class OrderStepRaceTests
{
    private readonly IntegrationTestFactory _factory;

    public OrderStepRaceTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("pack")]
    [InlineData("pack", "ship")]
    [InlineData("pack", "ship", "deliver")]
    public async Task Step_ShouldSaveOnce_WhenTheSameStepArrivesTwiceAtOnce(params string[] steps)
    {
        // Arrange
        var saves = new RacingSaves();
        await using WebApplicationFactory<Program> racing = await StartAsync(saves);
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient admin = _factory.CreateAdminClient();
        using HttpClient slowAdmin = AsAdmin(racing);
        await AdminOrderData.MoveAsync(admin, placed.Id, steps[..^1]);
        Order? afterTheFirst = null;
        saves.BeforeSave = async () =>
        {
            await AdminOrderData.MoveAsync(admin, placed.Id, steps[^1]);
            afterTheFirst = await placed.LoadAsync(_factory);
        };

        // Act
        HttpResponseMessage second = await AdminOrderData.StepAsync(slowAdmin, placed.Id, steps[^1]);
        HttpResponseMessage retry = await AdminOrderData.StepAsync(admin, placed.Id, steps[^1]);

        // Assert
        await AssertLostAsync(second, saves);
        Assert.Equal(HttpStatusCode.NoContent, retry.StatusCode);
        Order order = await placed.LoadAsync(_factory);
        Assert.Equal(afterTheFirst!.Status, order.Status);
        Assert.Equal(afterTheFirst.UpdatedOnUtc, order.UpdatedOnUtc);
        Assert.Equal(steps[^1] == "deliver" ? 1 : 0, (await placed.PaymentsAsync(_factory)).Count);
    }

    [Theory]
    [InlineData]
    [InlineData("pack", "ship")]
    public async Task Cancel_ShouldGiveBackTheStockAndTheCouponUseOnce_WhenItArrivesTwiceAtOnce(params string[] steps)
    {
        // Arrange
        var saves = new RacingSaves();
        await using WebApplicationFactory<Program> racing = await StartAsync(saves);
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient admin = _factory.CreateAdminClient();
        using HttpClient slowAdmin = AsAdmin(racing);
        await AdminOrderData.MoveAsync(admin, placed.Id, steps);
        saves.BeforeSave = async () => await AdminOrderData.MoveAsync(admin, placed.Id, "cancel");

        // Act
        HttpResponseMessage second = await AdminOrderData.StepAsync(slowAdmin, placed.Id, "cancel");

        // Assert
        await AssertLostAsync(second, saves);
        Assert.Equal(10, await placed.StockAsync(_factory));
        Assert.Equal(0, await PlacedOrder.CouponUsesAsync(_factory));
    }

    [Fact]
    public async Task Deliver_ShouldReturnConflict_WhenTheOrderIsCancelledAtTheSameMoment()
    {
        // Arrange
        var saves = new RacingSaves();
        await using WebApplicationFactory<Program> racing = await StartAsync(saves);
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient admin = _factory.CreateAdminClient();
        using HttpClient slowAdmin = AsAdmin(racing);
        await AdminOrderData.MoveAsync(admin, placed.Id, "pack", "ship");
        saves.BeforeSave = async () => await AdminOrderData.MoveAsync(admin, placed.Id, "cancel");

        // Act
        HttpResponseMessage delivered = await AdminOrderData.StepAsync(slowAdmin, placed.Id, "deliver");

        // Assert
        await AssertLostAsync(delivered, saves);
        Order order = await placed.LoadAsync(_factory);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Null(order.DeliveredOnUtc);
        Assert.Null(order.PaidOnUtc);
        Assert.Empty(await placed.PaymentsAsync(_factory));
        Assert.Equal(10, await placed.StockAsync(_factory));
    }

    [Fact]
    public async Task Cancel_ShouldReturnConflict_WhenTheOrderIsDeliveredAtTheSameMoment()
    {
        // Arrange
        var saves = new RacingSaves();
        await using WebApplicationFactory<Program> racing = await StartAsync(saves);
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient admin = _factory.CreateAdminClient();
        using HttpClient slowAdmin = AsAdmin(racing);
        await AdminOrderData.MoveAsync(admin, placed.Id, "pack", "ship");
        saves.BeforeSave = async () => await AdminOrderData.MoveAsync(admin, placed.Id, "deliver");

        // Act
        HttpResponseMessage cancelled = await AdminOrderData.StepAsync(slowAdmin, placed.Id, "cancel");

        // Assert
        await AssertLostAsync(cancelled, saves);
        Order order = await placed.LoadAsync(_factory);
        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Null(order.CancelledOnUtc);
        Assert.NotNull(order.PaidOnUtc);
        Assert.Single(await placed.PaymentsAsync(_factory));
        Assert.Equal(7, await placed.StockAsync(_factory));
        Assert.Equal(1, await PlacedOrder.CouponUsesAsync(_factory));
    }

    private static async Task AssertLostAsync(HttpResponseMessage response, RacingSaves saves)
    {
        Assert.IsType<DbUpdateConcurrencyException>(saves.Failure);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        ApiProblemDetails? problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(TestContext.Current.CancellationToken);
        Assert.Equal("Concurrency.Conflict", problem!.Code);
    }

    // A second host whose requests can be made to lose.
    private async Task<WebApplicationFactory<Program>> StartAsync(RacingSaves saves)
    {
        WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(saves))));

        // Starting a host seeds development data into an empty database, so it is started before the test's reset.
        factory.CreateClient().Dispose();
        await _factory.ResetDatabaseAsync();

        return factory;
    }

    private static HttpClient AsAdmin(WebApplicationFactory<Program> factory)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", TestAuthenticationHandler.AuthenticationScheme);
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, Roles.Admin);

        return client;
    }
}
