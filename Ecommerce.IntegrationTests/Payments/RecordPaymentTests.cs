using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Shared;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.IntegrationTests.Payments;

public sealed class RecordPaymentTests
{
    private readonly IntegrationTestFactory _factory;

    public RecordPaymentTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Return_ShouldRecordThePaymentAndSendTheBrowserToTheOrder()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(payments, FakeSslCommerz.Entry(reference));

        // Act
        HttpResponseMessage response = await payments.CallbackAsync("return", reference);

        // Assert
        AssertRedirect(response, $"{PaymentHost.ShopUrl}/orders/{order.Id}");

        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal("BANK1", payment.GatewayId);
        Assert.Null(payment.AttentionReason);
        Order paid = await order.LoadAsync(_factory);
        Assert.Equal(payment.UpdatedOnUtc, paid.PaidOnUtc);
        Assert.Equal(OrderStatus.Placed, paid.Status);

        (string method, _, Dictionary<string, string> fields) = payments.Gateway.Requests.Last();
        Assert.Equal("GET", method);
        Assert.Equal(reference, fields["tran_id"]);
        Assert.Equal(PaymentHost.StoreId, fields["store_id"]);
        Assert.Equal(payments.StorePassword, fields["store_passwd"]);
    }

    [Theory]
    [InlineData("return", "ipn")]
    [InlineData("ipn", "return")]
    public async Task ReturnAndNotice_ShouldRecordOnce_HoweverOftenTheyAreCalled(string first, string second)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(payments, FakeSslCommerz.Entry(reference, status: "VALIDATED"));
        await payments.CallbackAsync(first, reference);
        DateTime? paidOnUtc = (await order.LoadAsync(_factory)).PaidOnUtc;

        // Act
        await payments.CallbackAsync(second, reference);
        await payments.CallbackAsync(first, reference);
        HttpResponseMessage response = await payments.CallbackAsync("ipn", reference);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(paidOnUtc);
        Assert.Equal(paidOnUtc, (await order.LoadAsync(_factory)).PaidOnUtc);
        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(paidOnUtc, payment.UpdatedOnUtc);
    }

    [Theory]
    [InlineData("FAILED", PaymentStatus.Failed)]
    [InlineData("CANCELLED", PaymentStatus.Cancelled)]
    [InlineData("PROCESSING", PaymentStatus.Pending)]
    [InlineData("SOMETHING_NEW", PaymentStatus.Pending)]
    public async Task Notice_ShouldRecordWhatBecameOfAnUnpaidAttempt(string status, PaymentStatus expected)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(payments, FakeSslCommerz.Entry(reference, status));

        // Act
        HttpResponseMessage response = await payments.CallbackAsync("ipn", reference);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, Assert.Single(await order.PaymentsAsync(_factory)).Status);
        Assert.Null((await order.LoadAsync(_factory)).PaidOnUtc);
        // The customer can try again.
        Assert.Equal(HttpStatusCode.OK, (await payments.PayAsync(order)).StatusCode);
    }

    [Theory]
    [InlineData(200, """{"APIConnect":"DONE","no_of_trans_found":0}""")]
    [InlineData(200, """{"APIConnect":"FAILED"}""")]
    [InlineData(200, """{"APIConnect":"INVALID_REQUEST"}""")]
    [InlineData(200, """{"APIConnect":"DONE","no_of_trans_found":1}""")]
    [InlineData(200, "<html>Maintenance</html>")]
    [InlineData(500, "")]
    public async Task Return_ShouldStillRedirectAndChangeNothing_WhenTheGatewayGivesNoAnswer(int status, string body)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        payments.Gateway.Query = _ => (status, body);

        // Act
        HttpResponseMessage response = await payments.CallbackAsync("return", reference);

        // Assert
        AssertRedirect(response, $"{PaymentHost.ShopUrl}/orders/{order.Id}");
        Assert.Equal(PaymentStatus.Pending, Assert.Single(await order.PaymentsAsync(_factory)).Status);
        Assert.Null((await order.LoadAsync(_factory)).PaidOnUtc);
    }

    // Anyone can post to these addresses, so what the form says about the payment counts for nothing.
    [Fact]
    public async Task Return_ShouldChangeNothing_WhenTheFormClaimsAPaymentTheGatewayDoesNot()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(payments, FakeSslCommerz.Entry(reference, status: "PROCESSING"));

        // Act
        await payments.CallbackAsync(
            "return", reference, ("status", "VALID"), ("val_id", "VAL1"), ("amount", "400.00"), ("currency", "BDT"), ("risk_level", "0"));

        // Assert
        Assert.Equal(PaymentStatus.Pending, Assert.Single(await order.PaymentsAsync(_factory)).Status);
        Assert.Null((await order.LoadAsync(_factory)).PaidOnUtc);
    }

    [Theory]
    [InlineData("399.99", "BDT", "0", PaymentAttentionReason.AmountMismatch)]
    [InlineData("400.00", "USD", "0", PaymentAttentionReason.AmountMismatch)]
    [InlineData("400.00", "BDT", "1", PaymentAttentionReason.RiskHold)]
    [InlineData("4,00", "BDT", "0", PaymentAttentionReason.AmountMismatch)]
    public async Task Notice_ShouldLeaveTheOrderUnpaid_WhenThePaymentNeedsAnAdmin(
        string amount, string currency, string risk, PaymentAttentionReason reason)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(payments, FakeSslCommerz.Entry(reference, amount: amount, currency: currency, risk: risk));

        // Act
        await payments.CallbackAsync("ipn", reference);

        // Assert
        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.NeedsAttention, payment.Status);
        Assert.Equal(reason, payment.AttentionReason);
        Assert.Null((await order.LoadAsync(_factory)).PaidOnUtc);
    }

    // null leaves the field out of the answer.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2")]
    public async Task Notice_ShouldHoldThePayment_WhenTheGatewayDoesNotSayItIsSafe(string? risk)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        JsonObject entry = JsonSerializer.SerializeToNode(FakeSslCommerz.Entry(reference))!.AsObject();
        entry.Remove("risk_level");

        if (risk is not null)
        {
            entry["risk_level"] = risk;
        }

        GatewaySays(payments, entry);

        // Act
        await payments.CallbackAsync("ipn", reference);

        // Assert
        Assert.Equal(PaymentAttentionReason.RiskHold, Assert.Single(await order.PaymentsAsync(_factory)).AttentionReason);
        Assert.Null((await order.LoadAsync(_factory)).PaidOnUtc);
    }

    // A value that parses as JSON and can't be read as text.
    [Theory]
    [InlineData("status")]
    [InlineData("tran_id")]
    [InlineData("currency_type")]
    public async Task Return_ShouldChangeNothing_WhenAValueCanNotBeRead(string field)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        string answer = FakeSslCommerz.Found(FakeSslCommerz.Entry(reference));
        string value = field switch { "status" => "VALID", "tran_id" => reference, _ => "BDT" };
        string broken = answer.Replace($"\"{field}\":\"{value}\"", $"\"{field}\":\"\\uD800\"", StringComparison.Ordinal);
        Assert.NotEqual(answer, broken);
        payments.Gateway.Query = _ => (200, broken);

        // Act
        HttpResponseMessage response = await payments.CallbackAsync("return", reference);

        // Assert
        AssertRedirect(response, $"{PaymentHost.ShopUrl}/orders/{order.Id}");
        Assert.Equal(PaymentStatus.Pending, Assert.Single(await order.PaymentsAsync(_factory)).Status);
        Assert.Null((await order.LoadAsync(_factory)).PaidOnUtc);
    }

    [Fact]
    public async Task Return_ShouldRecordThePayment_WhenTheAnswerNamesAnUnknownCharset()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(payments, FakeSslCommerz.Entry(reference));
        payments.Gateway.ContentType = "application/json; charset=utf8";

        // Act
        await payments.CallbackAsync("return", reference);

        // Assert
        Assert.NotNull((await order.LoadAsync(_factory)).PaidOnUtc);
    }

    [Fact]
    public async Task Return_ShouldRecordAUsdPayment()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        PlacedOrder order = await payments.PlaceOrderAsync(international: true);
        string reference = await payments.StartAttemptAsync(order);
        Money total = (await order.LoadAsync(_factory)).TotalPrice;
        string amount = total.Amount.ToString("0.00", CultureInfo.InvariantCulture);
        Dictionary<string, string> asked = payments.Gateway.Requests.Last(request => request.Method == "POST").Fields;
        GatewaySays(payments, FakeSslCommerz.Entry(reference, amount: amount, currency: "USD"));

        // Act
        HttpResponseMessage response = await payments.CallbackAsync("return", reference);

        // Assert
        Assert.Equal("USD", total.Currency.Code);
        Assert.Equal("USD", asked["currency"]);
        Assert.Equal(amount, asked["total_amount"]);
        AssertRedirect(response, $"{PaymentHost.ShopUrl}/orders/{order.Id}");
        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal("USD", payment.Amount.Currency.Code);
        Assert.NotNull((await order.LoadAsync(_factory)).PaidOnUtc);
    }

    [Fact]
    public async Task Notice_ShouldRecordALatePayment_WhenTheOrderWasCancelled()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        using HttpClient customer = payments.ClientFor(order.Customer.Id.Value);
        Assert.Equal(HttpStatusCode.NoContent, (await CancelAsync(customer, order)).StatusCode);
        GatewaySays(payments, FakeSslCommerz.Entry(reference));

        // Act
        await payments.CallbackAsync("ipn", reference);

        // Assert
        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentAttentionReason.LatePayment, payment.AttentionReason);
        Assert.Null((await order.LoadAsync(_factory)).PaidOnUtc);
    }

    [Fact]
    public async Task Notice_ShouldRecordADuplicatePayment_WhenASecondAttemptIsPaidToo()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string first) = await payments.StartPaymentAsync();
        string second = await payments.StartAttemptAsync(order);
        payments.Gateway.Query = reference => (200, FakeSslCommerz.Found(FakeSslCommerz.Entry(reference, bankId: reference)));
        await payments.CallbackAsync("ipn", first);

        // Act
        await payments.CallbackAsync("ipn", second);

        // Assert
        List<Payment> attempts = await order.PaymentsAsync(_factory);
        Assert.Equal(PaymentStatus.Succeeded, attempts.Single(payment => payment.Reference == first).Status);
        Assert.Equal(PaymentAttentionReason.DuplicatePayment, attempts.Single(payment => payment.Reference == second).AttentionReason);
    }

    [Fact]
    public async Task Notice_ShouldPayTheOrderAndAskAnAdmin_WhenOneAttemptWasPaidTwice()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(
            payments,
            FakeSslCommerz.Entry(reference, status: "FAILED", bankId: "BANK0"),
            FakeSslCommerz.Entry(reference),
            FakeSslCommerz.Entry(reference, bankId: "BANK2"));

        // Act
        await payments.CallbackAsync("ipn", reference);

        // Assert
        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentAttentionReason.DuplicatePayment, payment.AttentionReason);
        Assert.NotNull((await order.LoadAsync(_factory)).PaidOnUtc);
    }

    // What the gateway says about one order's reference never pays another order.
    [Fact]
    public async Task Notice_ShouldNotPayAnotherOrder_WithThisOrdersReference()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder orderA, string referenceA) = await payments.StartPaymentAsync();
        (PlacedOrder orderB, string referenceB) = await payments.StartPaymentAsync();
        // Asked about either reference, the gateway answers with the payment made under A's.
        GatewaySays(payments, FakeSslCommerz.Entry(referenceA));

        // Act
        await payments.CallbackAsync("ipn", referenceB);
        await payments.CallbackAsync("ipn", referenceA, ("value_a", orderB.Id.ToString()), ("order_id", orderB.Id.ToString()));

        // Assert
        Assert.NotNull((await orderA.LoadAsync(_factory)).PaidOnUtc);
        Assert.Null((await orderB.LoadAsync(_factory)).PaidOnUtc);
        Assert.Equal(PaymentStatus.Pending, Assert.Single(await orderB.PaymentsAsync(_factory)).Status);
    }

    [Theory]
    [InlineData("redirect")]
    [InlineData("redirect_url")]
    [InlineData("success_url")]
    public async Task Return_ShouldNotGoWhereTheFormSays(string field)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();

        // Act
        HttpResponseMessage response = await payments.CallbackAsync("return", reference, (field, "https://elsewhere.example.test"));

        // Assert
        AssertRedirect(response, $"{PaymentHost.ShopUrl}/orders/{order.Id}");
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcd")]
    [InlineData("")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123456789")]
    public async Task ReturnAndNotice_ShouldAnswerAsUsual_WhenTheReferenceIsUnknown(string reference)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);

        // Act
        HttpResponseMessage returned = await payments.CallbackAsync("return", reference);
        HttpResponseMessage notified = await payments.CallbackAsync("ipn", reference);

        // Assert
        AssertRedirect(returned, $"{PaymentHost.ShopUrl}/orders");
        Assert.Equal(HttpStatusCode.OK, notified.StatusCode);
        Assert.Empty(payments.Gateway.Requests);
        // Only a reference that could be ours is looked for; the others are refused before.
        if (reference.Length == Payment.ReferenceLength)
        {
            Assert.Equal(2, payments.Logs.Entries.Count(entry =>
                entry.Message.Contains("names a payment this shop doesn't know", StringComparison.Ordinal)));
        }
    }

    // A form with this character can't be read at all.
    [Theory]
    [InlineData("return")]
    [InlineData("ipn")]
    public async Task ReturnAndNotice_ShouldRefuseAReferenceWithANul(string action)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);

        // Act
        HttpResponseMessage response = await payments.CallbackAsync(action, "has\0nul");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(payments.Gateway.Requests);
    }

    [Theory]
    [InlineData("return", "anything")]
    [InlineData("return", "")]
    [InlineData("return", "0123456789012345678901234567890123456789012345678901234567890123456789")]
    [InlineData("ipn", "anything")]
    [InlineData("ipn", "")]
    [InlineData("ipn", "0123456789012345678901234567890123456789012345678901234567890123456789")]
    public async Task ReturnAndNotice_ShouldReturnNotFound_WhenNoGatewayIsSetUp(string action, string reference)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        using var form = new FormUrlEncodedContent([new("tran_id", reference)]);

        // Act
        HttpResponseMessage response = await _factory.Client.PostAsync(
            $"/api/v1/payments/sslcommerz/{action}", form, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // Only a POST to one of the two exact paths does without the header.
    [Theory]
    [InlineData("POST", "/api/v1/orders/01930000-0000-7000-8000-000000000000/payments")]
    [InlineData("POST", "/api/v1/orders/01930000-0000-7000-8000-000000000000/cancel")]
    [InlineData("POST", "/api/v1/auth/logout")]
    [InlineData("POST", "/api/v1/payments/sslcommerz/return/")]
    [InlineData("POST", "/api/v1/payments/sslcommerz/IPN")]
    [InlineData("POST", "/api/v1/payments/sslcommerz/ipn/more")]
    [InlineData("PUT", "/api/v1/payments/sslcommerz/return")]
    [InlineData("DELETE", "/api/v1/payments/sslcommerz/ipn")]
    public async Task OtherRequests_ShouldStillNeedTheCsrfHeader(string method, string path)
    {
        // Arrange
        using HttpClient client = _factory.CreateClientForUser(Guid.CreateVersion7());
        client.DefaultRequestHeaders.Remove(IntegrationTestFactory.CsrfHeaderName);
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        // Act
        HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("Request.MissingCsrfHeader", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReturnAndNotice_ShouldShareALimitPerCaller()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(
            _factory, settings: ("RateLimiting:PaymentCallbacks:PermitLimit", "3"));
        await payments.CallbackAsync("return", "unknown");
        await payments.CallbackAsync("ipn", "unknown");
        Assert.Equal(HttpStatusCode.OK, (await payments.CallbackAsync("ipn", "unknown")).StatusCode);

        // Act
        HttpResponseMessage response = await payments.CallbackAsync("return", "unknown");

        // Assert
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.True(response.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task APaidOnlineOrder_ShouldBePackedAndNeverCancelled()
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(payments, FakeSslCommerz.Entry(reference));
        await payments.CallbackAsync("ipn", reference);
        using HttpClient customer = payments.ClientFor(order.Customer.Id.Value);
        using HttpClient admin = payments.ClientFor(Guid.CreateVersion7(), admin: true);

        // Act
        HttpResponseMessage byCustomer = await CancelAsync(customer, order);
        HttpResponseMessage byAdmin = await AdminOrderData.StepAsync(admin, order.Id, "cancel");
        HttpResponseMessage packed = await AdminOrderData.StepAsync(admin, order.Id, "pack");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, byCustomer.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, byAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, packed.StatusCode);
    }

    // Each race: the request on the left has read what it needs and is about to save when the other one runs.
    [Theory]
    [InlineData("return", "ipn")]
    [InlineData("ipn", "return")]
    public async Task ReturnAndNotice_ShouldRecordOnePayment_AtTheSameMoment(string held, string other)
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(payments, FakeSslCommerz.Entry(reference));
        HttpResponseMessage? otherResponse = null;
        saves.BeforeSave = async () => otherResponse = await payments.CallbackAsync(other, reference);

        // Act
        HttpResponseMessage response = await payments.CallbackAsync(held, reference);

        // Assert
        Assert.IsType<DbUpdateConcurrencyException>(saves.Failure);
        Assert.True((int)response.StatusCode < 400);
        Assert.True((int)otherResponse!.StatusCode < 400);
        Payment payment = Assert.Single(await order.PaymentsAsync(_factory));
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(payment.UpdatedOnUtc, (await order.LoadAsync(_factory)).PaidOnUtc);
    }

    [Fact]
    public async Task APayment_ShouldBeLate_WhenTheOrderIsCancelledAtTheSameMoment()
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(payments, FakeSslCommerz.Entry(reference));
        using HttpClient customer = payments.ClientFor(order.Customer.Id.Value);
        HttpResponseMessage? cancelled = null;
        saves.BeforeSave = async () => cancelled = await CancelAsync(customer, order);

        // Act
        HttpResponseMessage response = await payments.CallbackAsync("ipn", reference);

        // Assert
        Assert.IsType<DbUpdateConcurrencyException>(saves.Failure);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, cancelled!.StatusCode);
        Order result = await order.LoadAsync(_factory);
        Assert.Equal(OrderStatus.Cancelled, result.Status);
        Assert.Null(result.PaidOnUtc);
        Assert.Equal(PaymentAttentionReason.LatePayment, Assert.Single(await order.PaymentsAsync(_factory)).AttentionReason);
    }

    [Fact]
    public async Task ACancellation_ShouldBeRefused_WhenThePaymentIsRecordedAtTheSameMoment()
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(payments, FakeSslCommerz.Entry(reference));
        using HttpClient customer = payments.ClientFor(order.Customer.Id.Value);
        saves.BeforeSave = async () => await payments.CallbackAsync("ipn", reference);

        // Act
        HttpResponseMessage response = await CancelAsync(customer, order);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Order result = await order.LoadAsync(_factory);
        Assert.Equal(OrderStatus.Placed, result.Status);
        Assert.NotNull(result.PaidOnUtc);
        Assert.Equal(PaymentStatus.Succeeded, Assert.Single(await order.PaymentsAsync(_factory)).Status);
        Assert.Equal(7, await order.StockAsync(_factory));
    }

    [Fact]
    public async Task TwoAttempts_ShouldPayTheOrderOnce_WhenBothArePaidAtTheSameMoment()
    {
        // Arrange
        var saves = new RacingSaves();
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory, saves);
        (PlacedOrder order, string first) = await payments.StartPaymentAsync();
        string second = await payments.StartAttemptAsync(order);
        payments.Gateway.Query = reference => (200, FakeSslCommerz.Found(FakeSslCommerz.Entry(reference, bankId: reference)));
        saves.BeforeSave = async () => await payments.CallbackAsync("ipn", second);

        // Act
        await payments.CallbackAsync("ipn", first);

        // Assert
        Assert.IsType<DbUpdateConcurrencyException>(saves.Failure);
        List<Payment> attempts = await order.PaymentsAsync(_factory);
        Assert.Equal(PaymentStatus.Succeeded, attempts.Single(payment => payment.Reference == second).Status);
        Assert.Equal(PaymentAttentionReason.DuplicatePayment, attempts.Single(payment => payment.Reference == first).AttentionReason);
        Assert.NotNull((await order.LoadAsync(_factory)).PaidOnUtc);
    }

    // Asking about a payment puts the store password in the address. It must appear in no log, trace or answer.
    [Theory]
    [InlineData("answers")]
    [InlineData("fails")]
    [InlineData("is down")]
    public async Task Return_ShouldNotWriteTheStorePasswordAnywhere(string gateway)
    {
        // Arrange
        await using PaymentHost payments = await PaymentHost.CreateAsync(_factory);
        (PlacedOrder order, string reference) = await payments.StartPaymentAsync();
        GatewaySays(payments, FakeSslCommerz.Entry(reference));

        if (gateway == "fails")
        {
            payments.Gateway.Query = _ => (500, "");
        }
        else if (gateway == "is down")
        {
            await payments.Gateway.StopAsync();
        }

        payments.Logs.Entries.Clear();
        using var activities = new ActivityRecorder();

        // Act
        HttpResponseMessage response = await payments.CallbackAsync("return", reference);
        string answer = $"{response.Headers} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}";

        // Assert
        if (gateway == "is down")
        {
            AssertRedirect(response, $"{PaymentHost.ShopUrl}/orders/{order.Id}");
            Assert.Equal(PaymentStatus.Pending, Assert.Single(await order.PaymentsAsync(_factory)).Status);
        }

        Assert.Contains(activities.Values, value => value.Contains("merchantTransIDvalidationAPI.php", StringComparison.Ordinal));
        Assert.NotEmpty(payments.Logs.Entries);
        Assert.DoesNotContain(payments.StorePassword, answer, StringComparison.Ordinal);
        Assert.DoesNotContain(activities.Values, value => value.Contains(payments.StorePassword, StringComparison.Ordinal));
        Assert.DoesNotContain(payments.Logs.Entries, entry =>
            $"{entry.Message} {entry.Exception}".Contains(payments.StorePassword, StringComparison.Ordinal));
    }

    private static void GatewaySays(PaymentHost payments, params object[] entries)
    {
        string answer = FakeSslCommerz.Found(entries);
        payments.Gateway.Query = _ => (200, answer);
    }

    private static void AssertRedirect(HttpResponseMessage response, string address)
    {
        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        Assert.Equal(address, response.Headers.Location!.OriginalString);
    }

    private static Task<HttpResponseMessage> CancelAsync(HttpClient customer, PlacedOrder order)
    {
        return customer.PostAsync($"/api/v1/orders/{order.Id}/cancel", null, TestContext.Current.CancellationToken);
    }
}
