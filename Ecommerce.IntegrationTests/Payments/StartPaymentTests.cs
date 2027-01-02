using System.Net;
using System.Net.Http.Json;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Orders;
using Ecommerce.Application.Payments.StartPayment;
using Ecommerce.Application.Shop.GetShopSettings;
using Ecommerce.Domain.Payments;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Logging;

namespace Ecommerce.IntegrationTests.Payments;

public sealed class StartPaymentTests
{
    private readonly IntegrationTestFactory _factory;

    public StartPaymentTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task StartPayment_ShouldSaveAnAttemptAndReturnTheGatewaysPage()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();

        // Act
        HttpResponseMessage response = await payments.PayAsync(order);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        PaymentRedirectResponse redirect = (await response.Content.ReadFromJsonAsync<PaymentRedirectResponse>(TestContext.Current.CancellationToken))!;
        Assert.Equal(FakeSslCommerz.PageUrl, redirect.RedirectUrl.OriginalString);

        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.Equal(400m, payment.Amount.Amount);
        Assert.Equal("BDT", payment.Amount.Currency.Code);
        Assert.Equal(30, payment.Reference!.Length);
        Assert.Null((await order.LoadAsync(_factory)).PaidOnUtc);

        (string method, string path, Dictionary<string, string> fields) = Assert.Single(payments.Gateway.Requests);
        Assert.Equal("POST", method);
        Assert.Equal("/gwprocess/v4/api.php", path);
        Assert.Equal(PaymentHost.StoreId, fields["store_id"]);
        Assert.Equal(payments.StorePassword, fields["store_passwd"]);
        Assert.Equal(payment.Reference, fields["tran_id"]);
        Assert.Equal("400.00", fields["total_amount"]);
        Assert.Equal("BDT", fields["currency"]);
        Assert.Equal($"{PaymentHost.ShopUrl}/api/v1/payments/sslcommerz/return", fields["success_url"]);
        Assert.Equal(fields["success_url"], fields["fail_url"]);
        Assert.Equal(fields["success_url"], fields["cancel_url"]);
        Assert.Equal($"{PaymentHost.ShopUrl}/api/v1/payments/sslcommerz/ipn", fields["ipn_url"]);
    }

    // The order has a name, an address and a phone, and its customer an email. None of them goes to the gateway.
    [Fact]
    public async Task StartPayment_ShouldSendAMadeUpCustomer()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();

        // Act
        await payments.PayAsync(order);

        // Assert
        Dictionary<string, string> fields = Assert.Single(payments.Gateway.Requests).Fields;
        Assert.Equal("Sample Customer", fields["cus_name"]);
        Assert.Equal("customer@example.com", fields["cus_email"]);

        string sent = string.Join("\n", fields.Values);
        Assert.DoesNotContain(OrderData.Address.FullName, sent, StringComparison.Ordinal);
        Assert.DoesNotContain(OrderData.Address.Line1, sent, StringComparison.Ordinal);
        Assert.DoesNotContain(order.Customer.Email.Value, sent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(200, """{"status":"FAILED","failedreason":"Store Credential Error"}""", null)]
    [InlineData(200, """{"status":"SUCCESS"}""", null)]
    [InlineData(200, """{"status":"SUCCESS","GatewayPageURL":"https://elsewhere.example.test/pay"}""", null)]
    [InlineData(200, """{"status":"SUCCESS","GatewayPageURL":"http://sandbox.sslcommerz.com/pay"}""", null)]
    [InlineData(200, "<html>Maintenance</html>", null)]
    [InlineData(200, "[]", null)]
    [InlineData(500, """{"status":"SUCCESS","GatewayPageURL":"https://sandbox.sslcommerz.com/pay"}""", null)]
    [InlineData(307, "", "https://sandbox.sslcommerz.com/elsewhere")]
    // Half of a surrogate pair: it parses, and can't be read as text.
    [InlineData(200, """{"status":"\uD800"}""", null)]
    [InlineData(200, """{"status":"SUCCESS","GatewayPageURL":"\uD800"}""", null)]
    public async Task StartPayment_ShouldKeepTheOrderAndAllowARetry_WhenNoPageCanBeOpened(int status, string body, string? location)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();
        (int Status, string Body, string? Location) working = payments.Gateway.Session;
        payments.Gateway.Session = (status, body, location);

        // Act
        HttpResponseMessage response = await payments.PayAsync(order);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "Payment.GatewayUnavailable");
        Assert.Equal(PaymentStatus.Failed, Assert.Single(await order.PaymentsAsync(_factory)).Status);
        Assert.Null((await order.LoadAsync(_factory)).PaidOnUtc);
        // A redirect isn't followed.
        Assert.Single(payments.Gateway.Requests);

        payments.Gateway.Session = working;
        Assert.Equal(HttpStatusCode.OK, (await payments.PayAsync(order)).StatusCode);
        Assert.Equal(2, (await order.PaymentsAsync(_factory)).Count);
    }

    // A silent gateway is given up on after the client's own timeout, so that case takes as long.
    [Theory]
    [InlineData("is down")]
    [InlineData("does not answer")]
    public async Task StartPayment_ShouldFailTheAttempt_WhenTheGatewayCanNotBeReached(string gateway)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();

        if (gateway == "is down")
        {
            await payments.Gateway.StopAsync();
        }
        else
        {
            payments.Gateway.IsSilent = true;
        }

        // Act
        HttpResponseMessage response = await payments.PayAsync(order);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "Payment.GatewayUnavailable");
        Assert.Equal(PaymentStatus.Failed, Assert.Single(await order.PaymentsAsync(_factory)).Status);
    }

    [Fact]
    public async Task StartPayment_ShouldReadTheAnswer_WhenItNamesAnUnknownCharset()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();
        payments.Gateway.ContentType = "application/json; charset=utf8";

        // Act
        HttpResponseMessage response = await payments.PayAsync(order);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The password goes to the gateway and nowhere else: not into a log, a trace or an answer.
    [Theory]
    [InlineData(200)]
    [InlineData(500)]
    public async Task StartPayment_ShouldNotWriteTheStorePasswordAnywhere(int gatewayStatus)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();
        payments.Gateway.Session = payments.Gateway.Session with { Status = gatewayStatus };
        using var activities = new ActivityRecorder();

        // Act
        HttpResponseMessage response = await payments.PayAsync(order);
        string answer = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(payments.StorePassword, Assert.Single(payments.Gateway.Requests).Fields["store_passwd"]);
        Assert.Contains(activities.Values, value => value.Contains("sandbox.sslcommerz.com", StringComparison.Ordinal));
        Assert.NotEmpty(payments.Logs.Entries);
        Assert.DoesNotContain(payments.StorePassword, answer, StringComparison.Ordinal);
        Assert.DoesNotContain(activities.Values, value => value.Contains(payments.StorePassword, StringComparison.Ordinal));
        Assert.DoesNotContain(payments.Logs.Entries, entry =>
            $"{entry.Message} {entry.Exception}".Contains(payments.StorePassword, StringComparison.Ordinal));
    }

    [Fact]
    public async Task StartPayment_ShouldReturnUnauthorized_WhenNotSignedIn()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();
        using HttpClient client = payments.Anonymous();

        // Act
        HttpResponseMessage response = await client.PostAsync($"/api/v1/orders/{order.Id}/payments", null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await order.PaymentsAsync(_factory));
    }

    // An admin pays no one else's order either.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartPayment_ShouldReturnNotFound_ForAnotherUsersOrder(bool admin)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();
        using HttpClient client = payments.ClientFor(Guid.CreateVersion7(), admin);

        // Act
        HttpResponseMessage response = await client.PostAsync($"/api/v1/orders/{order.Id}/payments", null, TestContext.Current.CancellationToken);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Order.NotFound");
        Assert.Empty(await order.PaymentsAsync(_factory));
        Assert.Empty(payments.Gateway.Requests);
    }

    [Theory]
    [InlineData("UPDATE orders SET payment_method = 1", "Order.NotPayableOnline")]
    [InlineData("UPDATE orders SET paid_on_utc = now()", "Order.AlreadyPaid")]
    [InlineData("UPDATE orders SET status = 5, cancelled_on_utc = now()", "Order.Cancelled")]
    [InlineData("UPDATE orders SET created_on_utc = now() - interval '31 minutes'", "Order.PaymentWindowClosed")]
    public async Task StartPayment_ShouldBeRefused_WhenTheOrderCanNotBePaid(string change, string code)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();
        await PlacedOrder.UpdateAsync(_factory, change);

        // Act
        HttpResponseMessage response = await payments.PayAsync(order);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, code);
        Assert.Empty(await order.PaymentsAsync(_factory));
        Assert.Empty(payments.Gateway.Requests);
    }

    // An attempt that got no payment page counts too: the gateway was called for it.
    [Fact]
    public async Task StartPayment_ShouldBeRefused_AfterFiveAttempts()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();
        (int Status, string Body, string? Location) working = payments.Gateway.Session;
        payments.Gateway.Session = (500, "", null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await payments.PayAsync(order)).StatusCode);
        payments.Gateway.Session = working;

        for (int attempt = 2; attempt <= 5; attempt++)
        {
            Assert.Equal(HttpStatusCode.OK, (await payments.PayAsync(order)).StatusCode);
        }

        // Act
        HttpResponseMessage response = await payments.PayAsync(order);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Order.TooManyPaymentAttempts");
        Assert.Equal(5, (await order.PaymentsAsync(_factory)).Count);
        Assert.Equal(5, payments.Gateway.Requests.Count);
    }

    [Fact]
    public async Task StartPayment_ShouldNotPassTheLimit_WhenTwoAreSentAtTheSameMoment()
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        PlacedOrder order = await payments.PlaceOrderAsync();

        for (int attempt = 1; attempt <= 4; attempt++)
        {
            await payments.PayAsync(order);
        }

        HttpResponseMessage? otherResponse = null;
        saves.BeforeSave = async () => otherResponse = await payments.PayAsync(order);

        // Act
        HttpResponseMessage response = await payments.PayAsync(order);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Concurrency.Conflict");
        Assert.Equal(HttpStatusCode.OK, otherResponse!.StatusCode);
        Assert.Equal(5, (await order.PaymentsAsync(_factory)).Count);
        Assert.Equal(5, payments.Gateway.Requests.Count);
    }

    [Fact]
    public async Task StartPayment_ShouldBeRefused_WhenTheOrderIsCancelledAtTheSameMoment()
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        PlacedOrder order = await payments.PlaceOrderAsync();
        using HttpClient customer = payments.ClientFor(order.Customer.Id.Value);
        HttpResponseMessage? cancelled = null;
        saves.BeforeSave = async () => cancelled = await customer.PostAsync($"/api/v1/orders/{order.Id}/cancel", null);

        // Act
        HttpResponseMessage response = await payments.PayAsync(order);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Concurrency.Conflict");
        Assert.Equal(HttpStatusCode.NoContent, cancelled!.StatusCode);
        Assert.Empty(await order.PaymentsAsync(_factory));
        Assert.Empty(payments.Gateway.Requests);
    }

    [Fact]
    public async Task StartPayment_ShouldReturnNotFound_WhenNoGatewayIsSetUp()
    {
        // Arrange
        PlacedOrder order = await PlacedOrder.CreateAsync(_factory);
        using HttpClient client = _factory.CreateClientForUser(order.Customer.Id.Value);

        // Act
        HttpResponseMessage response = await client.PostAsync($"/api/v1/orders/{order.Id}/payments", null, TestContext.Current.CancellationToken);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Payment.NotAvailable");
    }

    [Fact]
    public async Task GetShopSettings_ShouldOfferOnlineInEveryMarket_WhenAGatewayIsSetUp()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        using HttpClient client = payments.Anonymous();

        // Act
        List<MarketSettingsResponse> markets = (await client.GetFromJsonAsync<List<MarketSettingsResponse>>(
            "/api/v1/shop/settings", TestContext.Current.CancellationToken))!;

        // Assert
        Assert.Equal(
            ["CashOnDelivery,Online", "Online"],
            markets.Select(market => string.Join(",", market.PaymentMethods)));
    }

    [Fact]
    public async Task PlaceOrder_ShouldBeRefused_WhenAnOnlineTotalIsBelowTheMinimum()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, settings: ("Payments:MinimumAmountBdt", "400.01"));

        // Act
        HttpResponseMessage response = (await payments.TryPlaceOrderAsync()).Response;

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Order.BelowOnlineMinimum");
    }

    // The reason and the gateway's id are the shop's business. The customer still sees that the payment needs it.
    [Fact]
    public async Task GetOrders_ShouldShowThePaymentsReasonAndGatewayIdToAdminsOnly()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync();
        await payments.PayAsync(order);
        await PlacedOrder.UpdateAsync(_factory, "UPDATE payments SET status = 5, attention_reason = 4, gateway_id = 'BANK123'");

        using HttpClient customer = payments.ClientFor(order.Customer.Id.Value);
        using HttpClient admin = payments.ClientFor(Guid.CreateVersion7(), admin: true);
        // The customer again, as an admin looking at their own orders.
        using HttpClient adminsOwn = payments.ClientFor(order.Customer.Id.Value, admin: true);

        // Act
        OrderResponse asCustomer = await GetAsync<OrderResponse>(customer, $"/api/v1/orders/{order.Id}");
        OrderResponse inCustomersList = Assert.Single((await GetAsync<PagedResponse<OrderResponse>>(customer, "/api/v1/orders")).Items);
        OrderResponse asAdmin = await GetAsync<OrderResponse>(admin, $"/api/v1/orders/{order.Id}");
        OrderResponse inAdminsSearch = Assert.Single((await GetAsync<PagedResponse<OrderResponse>>(admin, "/api/v1/admin/orders")).Items);
        OrderResponse inAdminsOwnList = Assert.Single((await GetAsync<PagedResponse<OrderResponse>>(adminsOwn, "/api/v1/orders")).Items);

        // Assert
        foreach (OrderResponse response in new[] { asCustomer, inCustomersList, inAdminsOwnList })
        {
            OrderPaymentResponse payment = Assert.Single(response.Payments);
            Assert.Equal("NeedsAttention", payment.Status);
            Assert.Null(payment.Reason);
            Assert.Null(payment.GatewayId);
        }

        foreach (OrderResponse response in new[] { asAdmin, inAdminsSearch })
        {
            OrderPaymentResponse payment = Assert.Single(response.Payments);
            Assert.Equal("RiskHold", payment.Reason);
            Assert.Equal("BANK123", payment.GatewayId);
        }
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string path)
    {
        return (await client.GetFromJsonAsync<T>(path, TestContext.Current.CancellationToken))!;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);

        ApiProblemDetails? problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal(code, problem.Code);
    }
}
