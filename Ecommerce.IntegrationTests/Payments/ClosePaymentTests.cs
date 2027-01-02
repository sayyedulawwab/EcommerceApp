using System.Net;
using System.Net.Http.Json;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.IntegrationTests.Payments;

// How an admin closes a payment that needs attention: refunded, or accepted.
public sealed class ClosePaymentTests
{
    private readonly IntegrationTestFactory _factory;

    public ClosePaymentTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task MarkPaymentRefunded_ShouldCloseThePaymentAndKeepItsReason()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, Payment payment) = await HoldAsync(payments);
        using HttpClient admin = Admin(payments);
        Assert.Single((await NeedingAttentionAsync(admin)).Items);

        // Act
        HttpResponseMessage response = await CloseAsync(admin, payment.Id.Value, "refunded", "Sent back in the panel");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Payment closed = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.Refunded, closed.Status);
        Assert.Equal(PaymentAttentionReason.RiskHold, closed.AttentionReason);
        Assert.Equal("Sent back in the panel", closed.Note?.Value);
        Assert.Null((await order.LoadAsync(_factory)).PaidOnUtc);
        Assert.Empty((await NeedingAttentionAsync(admin)).Items);
    }

    [Fact]
    public async Task AcceptPayment_ShouldPayTheOrder_WhenThePaymentWasHeldAsRisky()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, Payment payment) = await HoldAsync(payments);
        using HttpClient admin = Admin(payments);

        // Act
        HttpResponseMessage response = await CloseAsync(admin, payment.Id.Value, "accept", "Called the customer");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Payment closed = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.Succeeded, closed.Status);
        Assert.Equal(PaymentAttentionReason.RiskHold, closed.AttentionReason);
        Assert.Equal("Called the customer", closed.Note?.Value);
        Assert.Equal(closed.UpdatedOnUtc, (await order.LoadAsync(_factory)).PaidOnUtc);
        Assert.Equal(HttpStatusCode.NoContent, (await AdminOrderData.StepAsync(admin, order.Id, "pack")).StatusCode);
    }

    // The gateway calls again after the admin closed the payment: its answer hasn't changed, and nothing else may.
    [Theory]
    [InlineData("refunded", PaymentStatus.Refunded)]
    [InlineData("accept", PaymentStatus.Succeeded)]
    public async Task Notice_ShouldChangeNothing_AfterAnAdminClosedThePayment(string action, PaymentStatus expected)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, Payment payment) = await HoldAsync(payments);
        using HttpClient admin = Admin(payments);
        (await CloseAsync(admin, payment.Id.Value, action, "note")).EnsureSuccessStatusCode();

        // Act
        await payments.CallbackAsync("ipn", payment.Reference!);

        // Assert
        Assert.Equal(expected, Assert.Single(await order.PaymentsAsync(_factory)).Status);
    }

    // An order is marked paid by another attempt in the second case, and cancelled in the third.
    [Theory]
    [InlineData("UPDATE payments SET attention_reason = 3", "Payment.CannotAccept")]
    [InlineData("UPDATE orders SET paid_on_utc = now()", "Order.AlreadyPaid")]
    [InlineData("UPDATE orders SET status = 5, cancelled_on_utc = now()", "Order.Cancelled")]
    public async Task AcceptPayment_ShouldBeRefused_WhenItWouldNotPayAWaitingOrder(string change, string code)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, Payment payment) = await HoldAsync(payments);
        await PlacedOrder.UpdateAsync(_factory, change);
        using HttpClient admin = Admin(payments);

        // Act
        HttpResponseMessage response = await CloseAsync(admin, payment.Id.Value, "accept", "note");

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, code);
        Payment unchanged = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.NeedsAttention, unchanged.Status);
        Assert.Null(unchanged.Note);
    }

    [Theory]
    [InlineData("refunded")]
    [InlineData("accept")]
    public async Task ClosePayment_ShouldBeRefused_WhenThePaymentNeedsNoAttention(string action)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, _) = await payments.StartPaymentAsync();
        Payment pending = Assert.Single(await order.PaymentsAsync(_factory));
        using HttpClient admin = Admin(payments);

        // Act
        HttpResponseMessage response = await CloseAsync(admin, pending.Id.Value, action, "note");

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Payment.NoAttentionNeeded");
        Assert.Equal(PaymentStatus.Pending, Assert.Single(await order.PaymentsAsync(_factory)).Status);
    }

    [Theory]
    [InlineData("refunded")]
    [InlineData("accept")]
    public async Task ClosePayment_ShouldReturnBadRequest_WhenTheNoteHas501Characters(string action)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, Payment payment) = await HoldAsync(payments);
        using HttpClient admin = Admin(payments);

        // Act
        HttpResponseMessage response = await CloseAsync(admin, payment.Id.Value, action, new string('x', 501));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(PaymentStatus.NeedsAttention, Assert.Single(await order.PaymentsAsync(_factory)).Status);
    }

    [Theory]
    [InlineData("refunded")]
    [InlineData("accept")]
    public async Task ClosePayment_ShouldReturnNotFound_WhenThePaymentIsUnknown(string action)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        using HttpClient admin = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await CloseAsync(admin, Guid.CreateVersion7(), action, "note");

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Payment.NotFound");
    }

    [Theory]
    [InlineData("refunded")]
    [InlineData("accept")]
    public async Task ClosePayment_ShouldReturnForbidden_ForACustomer(string action)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, Payment payment) = await HoldAsync(payments);
        using HttpClient customer = payments.ClientFor(order.Customer.Id.Value);

        // Act
        HttpResponseMessage response = await CloseAsync(customer, payment.Id.Value, action, "note");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(PaymentStatus.NeedsAttention, Assert.Single(await order.PaymentsAsync(_factory)).Status);
    }

    // One admin has read the payment and is about to save when the other one closes it.
    [Theory]
    [InlineData("refunded", "accept", PaymentStatus.Succeeded)]
    [InlineData("accept", "refunded", PaymentStatus.Refunded)]
    [InlineData("refunded", "refunded", PaymentStatus.Refunded)]
    public async Task ClosePayment_ShouldLetOneAdminWin_WhenTwoCloseItAtTheSameMoment(string held, string other, PaymentStatus expected)
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        (PlacedOrder order, Payment payment) = await HoldAsync(payments);
        using HttpClient admin = Admin(payments);
        HttpResponseMessage? otherResponse = null;
        saves.BeforeSave = async () => otherResponse = await CloseAsync(admin, payment.Id.Value, other, "the other admin");

        // Act
        HttpResponseMessage response = await CloseAsync(admin, payment.Id.Value, held, "this admin");

        // Assert
        Assert.IsType<DbUpdateConcurrencyException>(saves.Failure);
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Concurrency.Conflict");
        Assert.Equal(HttpStatusCode.NoContent, otherResponse!.StatusCode);
        Payment closed = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(expected, closed.Status);
        Assert.Equal("the other admin", closed.Note?.Value);
        Assert.Equal(expected == PaymentStatus.Succeeded, (await order.LoadAsync(_factory)).PaidOnUtc is not null);
    }

    [Fact]
    public async Task GetOrder_ShouldShowTheNoteAndGatewayIdToAdminsOnly()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, Payment payment) = await HoldAsync(payments);
        using HttpClient admin = Admin(payments);
        using HttpClient customer = payments.ClientFor(order.Customer.Id.Value);
        (await CloseAsync(admin, payment.Id.Value, "refunded", "Only for the shop")).EnsureSuccessStatusCode();

        // Act
        OrderResponse asAdmin = (await admin.GetFromJsonAsync<OrderResponse>($"/api/v1/orders/{order.Id}", TestContext.Current.CancellationToken))!;
        string asCustomer = await customer.GetStringAsync($"/api/v1/orders/{order.Id}", TestContext.Current.CancellationToken);

        // Assert
        OrderPaymentResponse seen = Assert.Single(asAdmin.Payments);
        Assert.Equal("Refunded", seen.Status);
        Assert.Equal("RiskHold", seen.Reason);
        Assert.Equal("Only for the shop", seen.Note);
        Assert.Equal("BANK1", seen.GatewayId);
        Assert.Contains("\"Refunded\"", asCustomer, StringComparison.Ordinal);
        Assert.DoesNotContain("Only for the shop", asCustomer, StringComparison.Ordinal);
        Assert.DoesNotContain("BANK1", asCustomer, StringComparison.Ordinal);
    }

    // An online order whose payment the gateway called risky.
    private async Task<(PlacedOrder Order, Payment Payment)> HoldAsync(PaymentHost payments)
    {
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        payments.Gateway.Query = _ => (200, FakeSslCommerz.Found(FakeSslCommerz.Entry(reference, risk: "1")));
        await payments.CallbackAsync("ipn", reference);

        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentAttentionReason.RiskHold, payment.AttentionReason);

        return (order, payment);
    }

    private static HttpClient Admin(PaymentHost payments) => payments.ClientFor(Guid.CreateVersion7(), admin: true);

    // action is refunded or accept.
    private static Task<HttpResponseMessage> CloseAsync(HttpClient client, Guid paymentId, string action, string note)
    {
        return client.PostAsJsonAsync($"/api/v1/admin/payments/{paymentId}/{action}", new { note }, TestContext.Current.CancellationToken);
    }

    private static async Task<PagedResponse<OrderResponse>> NeedingAttentionAsync(HttpClient admin)
    {
        return (await admin.GetFromJsonAsync<PagedResponse<OrderResponse>>(
            "/api/v1/admin/orders?needsAttention=true", TestContext.Current.CancellationToken))!;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiProblemDetails>(TestContext.Current.CancellationToken))?.Code);
    }
}
