using System.Net;
using System.Net.Http.Json;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Orders.SearchOrders;
using Ecommerce.Domain.Orders;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;

namespace Ecommerce.IntegrationTests.Orders;

// POST /api/v1/admin/orders/{id}/pack, ship, deliver and cancel.
public sealed class AdminOrderStepTests
{
    private readonly IntegrationTestFactory _factory;

    public AdminOrderStepTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Step_ShouldTakeAnOrderToDeliveredAndRecordEachTime()
    {
        // Arrange
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient admin = _factory.CreateAdminClient();
        using HttpClient customer = _factory.CreateClientForUser(placed.Customer.Id.Value);

        // Act
        await AdminOrderData.MoveAsync(admin, placed.Id, "pack");
        PagedResponse<OrderResponse>? packed = await customer.GetFromJsonAsync<PagedResponse<OrderResponse>>(
            "/api/v1/orders?status=Packed", TestContext.Current.CancellationToken);
        await AdminOrderData.MoveAsync(admin, placed.Id, "ship", "deliver");

        // Assert
        Assert.Equal(placed.Id, Assert.Single(packed!.Items).Id);
        PagedResponse<OrderResponse>? page = await customer.GetFromJsonAsync<PagedResponse<OrderResponse>>(
            "/api/v1/orders", TestContext.Current.CancellationToken);
        OrderResponse order = Assert.Single(page!.Items);
        Assert.Equal("Delivered", order.Status);
        Assert.NotNull(order.PackedOnUtc);
        Assert.True(order.ShippedOnUtc >= order.PackedOnUtc);
        Assert.True(order.DeliveredOnUtc >= order.ShippedOnUtc);
        Assert.Null(order.CancelledOnUtc);
    }

    [Fact]
    public async Task Deliver_ShouldRecordTheCashOnce_WhenACashOrderIsDeliveredTwice()
    {
        // Arrange
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient admin = _factory.CreateAdminClient();
        using HttpClient customer = _factory.CreateClientForUser(placed.Customer.Id.Value);
        await AdminOrderData.MoveAsync(admin, placed.Id, "pack", "ship");
        Assert.Empty(await placed.PaymentsAsync(_factory));

        // Act
        await AdminOrderData.MoveAsync(admin, placed.Id, "deliver", "deliver");

        // Assert
        Order order = await placed.LoadAsync(_factory);
        Assert.Equal(order.DeliveredOnUtc, order.PaidOnUtc);
        PagedResponse<OrderResponse>? page = await customer.GetFromJsonAsync<PagedResponse<OrderResponse>>(
            "/api/v1/orders", TestContext.Current.CancellationToken);
        OrderResponse listed = Assert.Single(page!.Items);
        Assert.NotNull(listed.PaidOnUtc);
        OrderPaymentResponse payment = Assert.Single(listed.Payments);
        Assert.Equal(Assert.Single(await placed.PaymentsAsync(_factory)).Id.Value, payment.Id);
        Assert.Equal("Succeeded", payment.Status);
        Assert.Null(payment.Reason);
        Assert.Equal(listed.TotalPriceAmount, payment.Amount);
        Assert.Equal("BDT", payment.Currency);
        Assert.Equal(listed.PaidOnUtc, payment.CreatedOnUtc);
    }

    [Fact]
    public async Task Deliver_ShouldRecordNoCash_WhenTheOrderWasPaidOnline()
    {
        // Arrange: no market offers online payment yet, so the order is made a paid online one afterwards.
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        await PlacedOrder.UpdateAsync(_factory, "UPDATE orders SET payment_method = 2, paid_on_utc = now()");
        using HttpClient admin = _factory.CreateAdminClient();
        DateTime? paidOnUtc = (await placed.LoadAsync(_factory)).PaidOnUtc;

        // Act
        await AdminOrderData.MoveAsync(admin, placed.Id, "pack", "ship", "deliver");

        // Assert
        Assert.Equal(paidOnUtc, (await placed.LoadAsync(_factory)).PaidOnUtc);
        Assert.Empty(await placed.PaymentsAsync(_factory));
    }

    [Theory]
    [InlineData("pack")]
    [InlineData("pack", "ship")]
    [InlineData("pack", "ship", "deliver")]
    [InlineData("cancel")]
    public async Task Step_ShouldChangeNothing_WhenTheLastStepIsSentAgain(params string[] steps)
    {
        // Arrange
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient admin = _factory.CreateAdminClient();
        await AdminOrderData.MoveAsync(admin, placed.Id, steps);
        Order before = await placed.LoadAsync(_factory);
        int stock = await placed.StockAsync(_factory);

        // Act
        HttpResponseMessage response = await AdminOrderData.StepAsync(admin, placed.Id, steps[^1]);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Order after = await placed.LoadAsync(_factory);
        Assert.Equal(before.Status, after.Status);
        Assert.Equal(before.UpdatedOnUtc, after.UpdatedOnUtc);
        Assert.Equal(before.ShippedOnUtc, after.ShippedOnUtc);
        Assert.Equal(before.CancelledOnUtc, after.CancelledOnUtc);
        Assert.Equal(stock, await placed.StockAsync(_factory));
    }

    [Theory]
    [InlineData("ship")]
    [InlineData("deliver")]
    [InlineData("pack", "pack", "deliver")]
    [InlineData("pack", "ship", "pack")]
    public async Task Step_ShouldReturnConflict_WhenItSkipsAStepOrGoesBack(params string[] steps)
    {
        // Arrange
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient admin = _factory.CreateAdminClient();
        await AdminOrderData.MoveAsync(admin, placed.Id, steps[..^1]);
        OrderStatus status = (await placed.LoadAsync(_factory)).Status;

        // Act
        HttpResponseMessage response = await AdminOrderData.StepAsync(admin, placed.Id, steps[^1]);

        // Assert
        await AssertConflictAsync(response, "Order.InvalidStatusChange");
        Assert.Equal(status, (await placed.LoadAsync(_factory)).Status);
    }

    [Fact]
    public async Task Pack_ShouldReturnConflict_WhenAnOnlineOrderIsNotPaid()
    {
        // Arrange: no market offers online payment yet, so the order is made an online one afterwards.
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        await PlacedOrder.UpdateAsync(_factory, "UPDATE orders SET payment_method = 2");
        using HttpClient admin = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage unpaid = await AdminOrderData.StepAsync(admin, placed.Id, "pack");
        await PlacedOrder.UpdateAsync(_factory, "UPDATE orders SET paid_on_utc = now()");
        HttpResponseMessage paid = await AdminOrderData.StepAsync(admin, placed.Id, "pack");

        // Assert
        await AssertConflictAsync(unpaid, "Order.NotPaid");
        Assert.Equal(HttpStatusCode.NoContent, paid.StatusCode);
    }

    [Fact]
    public async Task Pack_ShouldReturnConflict_WhenTheOrderHasNoAddressAndCancellingShouldStillWork()
    {
        // Arrange: an order from before orders had an address.
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        await PlacedOrder.UpdateAsync(
            _factory,
            """
            UPDATE orders
            SET market = NULL, shipping_address_full_name = NULL, shipping_address_phone = NULL, shipping_address_line1 = NULL,
                shipping_address_line2 = NULL, shipping_address_city = NULL, shipping_address_postal_code = NULL,
                shipping_address_country = NULL
            """);
        using HttpClient admin = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage pack = await AdminOrderData.StepAsync(admin, placed.Id, "pack");
        HttpResponseMessage cancel = await AdminOrderData.StepAsync(admin, placed.Id, "cancel");

        // Assert
        await AssertConflictAsync(pack, "Order.NoAddress");
        Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        Assert.Equal(10, await placed.StockAsync(_factory));
    }

    [Theory]
    [InlineData]
    [InlineData("pack")]
    [InlineData("pack", "ship")]
    public async Task Cancel_ShouldGiveBackTheStockAndTheCouponUse_WhenTheOrderIsNotDelivered(params string[] steps)
    {
        // Arrange
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient admin = _factory.CreateAdminClient();
        await AdminOrderData.MoveAsync(admin, placed.Id, steps);
        Assert.Equal(7, await placed.StockAsync(_factory));

        // Act
        HttpResponseMessage response = await AdminOrderData.StepAsync(admin, placed.Id, "cancel");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Order order = await placed.LoadAsync(_factory);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.NotNull(order.CancelledOnUtc);
        Assert.Equal(10, await placed.StockAsync(_factory));
        Assert.Equal(0, await PlacedOrder.CouponUsesAsync(_factory));
    }

    [Fact]
    public async Task Cancel_ShouldReturnConflict_WhenTheOrderIsDelivered()
    {
        // Arrange
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient admin = _factory.CreateAdminClient();
        await AdminOrderData.MoveAsync(admin, placed.Id, "pack", "ship", "deliver");

        // Act
        HttpResponseMessage response = await AdminOrderData.StepAsync(admin, placed.Id, "cancel");

        // Assert
        await AssertConflictAsync(response, "Order.CannotCancel");
        Assert.Equal(7, await placed.StockAsync(_factory));
    }

    [Fact]
    public async Task Cancel_ShouldReturnConflict_WhenTheOrderIsPaid()
    {
        // Arrange
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        await PlacedOrder.UpdateAsync(_factory, "UPDATE orders SET payment_method = 2, paid_on_utc = now()");
        using HttpClient admin = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await AdminOrderData.StepAsync(admin, placed.Id, "cancel");

        // Assert
        await AssertConflictAsync(response, "Order.CannotCancel");
        Assert.Equal(7, await placed.StockAsync(_factory));
    }

    [Fact]
    public async Task CancelByTheCustomer_ShouldReturnConflict_WhenTheOrderIsPacked()
    {
        // Arrange
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient admin = _factory.CreateAdminClient();
        using HttpClient customer = _factory.CreateClientForUser(placed.Customer.Id.Value);
        await AdminOrderData.MoveAsync(admin, placed.Id, "pack");

        // Act
        HttpResponseMessage response = await customer.PostAsync($"/api/v1/orders/{placed.Id}/cancel", null, TestContext.Current.CancellationToken);

        // Assert
        await AssertConflictAsync(response, "Order.CannotCancel");
        Assert.Equal(7, await placed.StockAsync(_factory));
    }

    [Theory]
    [InlineData("pack")]
    [InlineData("ship")]
    [InlineData("deliver")]
    [InlineData("cancel")]
    public async Task Step_ShouldReturnForbidden_WhenACustomerAsks(string step)
    {
        // Arrange
        PlacedOrder placed = await PlacedOrder.CreateAsync(_factory);
        using HttpClient customer = _factory.CreateClientForUser(placed.Customer.Id.Value);

        // Act
        HttpResponseMessage response = await AdminOrderData.StepAsync(customer, placed.Id, step);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(OrderStatus.Placed, (await placed.LoadAsync(_factory)).Status);
    }

    [Theory]
    [InlineData("pack")]
    [InlineData("ship")]
    [InlineData("deliver")]
    [InlineData("cancel")]
    public async Task Step_ShouldReturnNotFound_WhenThereIsNoSuchOrder(string step)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        using HttpClient admin = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await AdminOrderData.StepAsync(admin, Guid.CreateVersion7(), step);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("pack")]
    [InlineData("ship")]
    [InlineData("deliver")]
    [InlineData("cancel")]
    public async Task Step_ShouldReturnBadRequest_WhenTheIdIsEmpty(string step)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        using HttpClient admin = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await AdminOrderData.StepAsync(admin, Guid.Empty, step);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        ApiProblemDetails? problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(TestContext.Current.CancellationToken);
        Assert.Equal(code, problem!.Code);
    }
}
