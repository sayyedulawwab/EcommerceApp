using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Ecommerce.API.Controllers;
using Ecommerce.API.Controllers.Orders;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Application.Abstractions.Payments;
using Ecommerce.Application.Orders.GetOrderQuote;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Users;
using Ecommerce.Infrastructure;
using Ecommerce.Infrastructure.Auth;
using Ecommerce.Infrastructure.Payments;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;

namespace Ecommerce.IntegrationTests.Payments;

// The app with online payment set up against FakeSslCommerz.
internal sealed class PaymentHost : IAsyncDisposable
{
    public const string ShopUrl = "https://shop.example.test";
    public const string StoreId = "test-store";

    private readonly IntegrationTestFactory _factory;

    private WebApplicationFactory<Program> _host = default!;

    private PaymentHost(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    public FakeSslCommerz Gateway { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    public AdjustableClock Clock { get; } = new();

    // New for every host: no password is written down anywhere.
    public string StorePassword { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    // The database is empty when this returns.
    public static async Task<PaymentHost> CreateAsync(
        IntegrationTestFactory factory,
        IInterceptor? interceptor = null,
        params (string Key, string Value)[] settings)
    {
        // The new host seeds the database when it has no users, and the seed can collide with rows an earlier test left.
        await factory.ResetDatabaseAsync();

        var payments = new PaymentHost(factory);
        await payments.Gateway.StartAsync();

        var configuration = new Dictionary<string, string?>
        {
            ["SslCommerz:StoreId"] = StoreId,
            ["SslCommerz:StorePassword"] = payments.StorePassword,
            ["Payments:ShopUrl"] = ShopUrl,
        };

        foreach ((string key, string value) in settings)
        {
            configuration[key] = value;
        }

        payments._host = factory.WithWebHostBuilder(builder =>
        {
            // The Development settings export telemetry to a collector that isn't here, and each host would wait
            // for it when it is disposed. UseSetting, because Program reads these before the app is built.
            builder.UseSetting("Otlp:LogsEndpoint", "");
            builder.UseSetting("Otlp:TracesEndpoint", "");
            builder.UseSetting("Otlp:MetricsEndpoint", "");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(configuration));
            builder.ConfigureLogging(logging => logging
                .AddProvider(payments.Logs)
                .AddFilter<CapturingLoggerProvider>((_, _) => true));
            builder.ConfigureTestServices(services =>
            {
                // The name of the typed client. The app's own handler stays; only where it connects changes.
                services.Configure<HttpClientFactoryOptions>(nameof(IPaymentGateway), client =>
                    client.HttpMessageHandlerBuilderActions.Add(handler =>
                        payments.Gateway.Redirect((SocketsHttpHandler)handler.PrimaryHandler)));

                services.AddSingleton<TimeProvider>(payments.Clock);

                if (interceptor is not null)
                {
                    services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(interceptor));
                }
            });
        });

        payments._host.CreateClient().Dispose();
        await factory.ResetDatabaseAsync();

        return payments;
    }

    // A client that isn't signed in.
    public HttpClient Anonymous() => _host.CreateClient();

    public HttpClient ClientFor(Guid userId, bool admin = false)
    {
        HttpClient client = _host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(TestAuthenticationHandler.AuthenticationScheme);
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.UserIdHeaderName, userId.ToString());

        if (admin)
        {
            client.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, Roles.Admin);
        }

        return client;
    }

    // A customer's new online order of 3 keyboards: 300 and the delivery fee of 100, in BDT. An international one
    // is in USD, at the total the quote gives. A coupon is one of 10 percent.
    public async Task<PlacedOrder> PlaceOrderAsync(bool international = false, Coupon? coupon = null)
    {
        (HttpResponseMessage response, User customer, Product keyboard) = await TryPlaceOrderAsync(international, coupon);
        response.EnsureSuccessStatusCode();

        Guid id = (await response.Content.ReadFromJsonAsync<IdResponse>())!.Id;

        return new PlacedOrder(id, customer, keyboard);
    }

    public async Task<(HttpResponseMessage Response, User Customer, Product Keyboard)> TryPlaceOrderAsync(
        bool international = false,
        Coupon? coupon = null)
    {
        User customer = UserData.Create($"{Guid.NewGuid():N}@example.com");
        // A test may place two orders, and category names and codes are unique.
        string suffix = $"{Guid.NewGuid():N}";
        Category category = CategoryData.Create($"Electronics {suffix}", suffix);
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, international ? "USD" : "BDT");

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.AddRange(customer, category, keyboard);

            if (coupon is not null)
            {
                db.Add(coupon);
            }

            await db.SaveChangesAsync();
        });

        using HttpClient client = ClientFor(customer.Id.Value);
        PlaceOrderRequest request = OrderData.Request(400m, (keyboard.Id.Value, 3)) with { PaymentMethod = "Online" };

        if (coupon is not null)
        {
            request = request with { CouponCode = coupon.Code.Value, ExpectedTotal = 370m };
        }

        if (international)
        {
            var quoteRequest = new GetOrderQuoteRequest("International", [new GetOrderQuoteItemRequest(keyboard.Id.Value, 3)], null);
            HttpResponseMessage quoteResponse = await client.PostAsJsonAsync("/api/v1/orders/quote", quoteRequest);
            quoteResponse.EnsureSuccessStatusCode();

            request = request with
            {
                Market = "International",
                Address = OrderData.Address with { Country = "US" },
                ExpectedTotal = (await quoteResponse.Content.ReadFromJsonAsync<OrderQuoteResponse>())!.Total,
            };
        }

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/orders", request);

        return (response, customer, keyboard);
    }

    public async Task<HttpResponseMessage> PayAsync(PlacedOrder order)
    {
        using HttpClient client = ClientFor(order.Customer.Id.Value);

        return await client.PostAsync($"/api/v1/orders/{order.Id}/payments", null);
    }

    // An online order with one attempt to pay it.
    public async Task<(PlacedOrder Order, string Reference)> StartPaymentAsync()
    {
        PlacedOrder order = await PlaceOrderAsync();

        return (order, await StartAttemptAsync(order));
    }

    public async Task<string> StartAttemptAsync(PlacedOrder order)
    {
        (await PayAsync(order)).EnsureSuccessStatusCode();

        return Gateway.Requests.Last(request => request.Method == "POST").Fields["tran_id"];
    }

    // A call as the gateway's page makes it: a form from another site, signed in as nobody, without X-CSRF.
    // action is "return" or "ipn".
    public async Task<HttpResponseMessage> CallbackAsync(string action, string reference, params (string Name, string Value)[] more)
    {
        using HttpClient client = _host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false,
        });
        client.DefaultRequestHeaders.Remove(IntegrationTestFactory.CsrfHeaderName);
        client.DefaultRequestHeaders.Add("Origin", "null");

        using var form = new FormUrlEncodedContent(
        [
            new("tran_id", reference),
            .. more.Select(field => new KeyValuePair<string, string>(field.Name, field.Value)),
        ]);

        return await client.PostAsync($"/api/v1/payments/sslcommerz/{action}", form);
    }

    // What the app does every minute about payments nobody finished.
    public async Task RunJobAsync()
    {
        using UnfinishedPaymentsJob job = ActivatorUtilities.CreateInstance<UnfinishedPaymentsJob>(_host.Services);

        await job.RunRoundAsync(CancellationToken.None);
    }

    public async Task RunJobAfterAsync(TimeSpan time)
    {
        Clock.Advance(time);
        await RunJobAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        await Gateway.DisposeAsync();
        Logs.Dispose();
    }
}
