using System.Net;
using System.Net.Http.Json;
using Ecommerce.API.Controllers.Orders;
using Ecommerce.API.Controllers.Products;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Users;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Products;

// An edit and another write of the same product that overlap. One of the two runs on a second host and is held
// just before it saves, while the other runs from start to end, so each order of events happens every time.
public sealed class EditProductStockRaceTests
{
    private readonly IntegrationTestFactory _factory;

    public EditProductStockRaceTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task EditProduct_ShouldReturnStockChanged_WhenAnOrderIsSavedBetweenItsReadAndItsSave()
    {
        // Arrange
        var saves = new HookedSaves();
        await using WebApplicationFactory<Program> hooked = await CreateHookedFactoryAsync(saves);
        (User user, Category category, Product keyboard) = await SeedAsync();

        using HttpClient adminClient = AsAdmin(hooked);
        using HttpClient customer = _factory.CreateClientForUser(user.Id.Value);
        saves.BeforeSave = async () => await PlaceOrderAsync(customer, keyboard.Id);

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(category.Id), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Created, saves.Response?.StatusCode);
        await AssertConflictAsync(response, "Product.StockChanged");

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal("Mechanical Keyboard", saved.Name.Value);
        Assert.Equal(7, saved.Quantity);
    }

    [Fact]
    public async Task EditProduct_ShouldKeepTheStockRight_WhenItIsSavedBetweenAnOrdersReadAndItsSave()
    {
        // Arrange
        var saves = new HookedSaves();
        await using WebApplicationFactory<Program> hooked = await CreateHookedFactoryAsync(saves);
        (User user, Category category, Product keyboard) = await SeedAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();
        using HttpClient customer = AsUser(hooked, user.Id.Value);
        saves.BeforeSave = async () => await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(category.Id), cancellationToken: TestContext.Current.CancellationToken);

        // Act: the order read 10 in stock, and the edit sets 20 before the order is saved.
        HttpResponseMessage response = await PlaceOrderAsync(customer, keyboard.Id);
        HttpResponseMessage retried = await PlaceOrderAsync(customer, keyboard.Id);

        // Assert
        Assert.Equal(HttpStatusCode.OK, saves.Response?.StatusCode);
        await AssertConflictAsync(response, "Concurrency.Conflict");
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.Equal(17, (await FindAsync(keyboard.Id)).Quantity);
    }

    [Fact]
    public async Task EditProduct_ShouldReturnConcurrencyConflict_WhenAnotherEditThatKeptTheStockIsSavedFirst()
    {
        // Arrange
        var saves = new HookedSaves();
        await using WebApplicationFactory<Program> hooked = await CreateHookedFactoryAsync(saves);
        (_, Category category, Product keyboard) = await SeedAsync();

        using HttpClient slowAdmin = AsAdmin(hooked);
        using HttpClient fastAdmin = _factory.CreateAdminClient();
        EditProductRequest rename = CreateRequest(category.Id) with { Name = "Renamed keyboard", Quantity = 10 };
        saves.BeforeSave = async () => await fastAdmin.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", rename, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        HttpResponseMessage response = await slowAdmin.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(category.Id), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, saves.Response?.StatusCode);
        await AssertConflictAsync(response, "Concurrency.Conflict");

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal("Renamed keyboard", saved.Name.Value);
        Assert.Equal(10, saved.Quantity);
    }

    // A started host whose saves can be held.
    private async Task<WebApplicationFactory<Program>> CreateHookedFactoryAsync(HookedSaves saves)
    {
        WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(saves))));

        // Starting a host seeds development data into an empty database: start it, then reset.
        factory.CreateClient().Dispose();

        await _factory.ResetDatabaseAsync();

        return factory;
    }

    private static HttpClient AsUser(WebApplicationFactory<Program> factory, Guid userId)
    {
        HttpClient client = factory.CreateClient();

        client.DefaultRequestHeaders.Add("Authorization", TestAuthenticationHandler.AuthenticationScheme);
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.UserIdHeaderName, userId.ToString());

        return client;
    }

    private static HttpClient AsAdmin(WebApplicationFactory<Program> factory)
    {
        HttpClient client = AsUser(factory, TestAuthenticationHandler.UserId);

        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, Ecommerce.Application.Abstractions.Auth.Roles.Admin);

        return client;
    }

    // 10 keyboards in stock.
    private async Task<(User User, Category Category, Product Keyboard)> SeedAsync()
    {
        User user = UserData.Create();
        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.AddRange(user, category, keyboard);
            await db.SaveChangesAsync();
        });

        return (user, category, keyboard);
    }

    // The admin opened the form at 10 in stock and sets 20.
    private static EditProductRequest CreateRequest(CategoryId categoryId)
    {
        return new EditProductRequest
        {
            Name = "Wireless Keyboard",
            Description = "Low-profile wireless keyboard",
            PriceBdt = null,
            PriceUsd = 120m,
            Quantity = 20,
            ExpectedQuantity = 10,
            CategoryId = categoryId.Value
        };
    }

    private static Task<HttpResponseMessage> PlaceOrderAsync(HttpClient client, ProductId productId)
    {
        return client.PostAsJsonAsync("/api/v1/orders", new PlaceOrderRequest([new PlaceOrderProductRequest(productId.Value, 3)]), cancellationToken: TestContext.Current.CancellationToken);
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal(code, problem.Extensions["code"]?.ToString());
    }

    private Task<Product> FindAsync(ProductId id)
    {
        return _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AsNoTracking().SingleAsync(p => p.Id == id));
    }
}
