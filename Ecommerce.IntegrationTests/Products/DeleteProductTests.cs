using System.Net;
using System.Net.Http.Json;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Users;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ecommerce.IntegrationTests.Products;

public sealed class DeleteProductTests
{
    private readonly IntegrationTestFactory _factory;

    public DeleteProductTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task DeleteProduct_ShouldDeleteIt_WhenItHasNoOrders()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.DeleteAsync($"/api/v1/products/{keyboard.Id.Value}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        bool exists = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AnyAsync(p => p.Id == keyboard.Id));

        Assert.False(exists);
    }

    [Fact]
    public async Task DeleteProduct_ShouldDeleteItsPictures_WhenItHasSome()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();

        await ProductImageSetup.UploadAsync(adminClient, product);
        await ProductImageSetup.UploadAsync(adminClient, product);

        // Act
        HttpResponseMessage response = await adminClient.DeleteAsync($"/api/v1/products/{product.Id.Value}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await ProductImageSetup.ImagesAsync(_factory, product));
        Assert.Empty(await ProductImageSetup.FilesAsync(_factory, product));
    }

    [Fact]
    public async Task DeleteProduct_ShouldSucceedAndLogTheKey_WhenAPicturesFileCannotBeDeleted()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        var storage = new HookedFileStorage(_factory.Services.GetRequiredService<IFileStorage>());
        using var logs = new CapturingLoggerProvider();

        await using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
            builder.ConfigureTestServices(services => services.AddSingleton<IFileStorage>(storage));
        });

        // Starting a host seeds development data into an empty database: start it, then reset.
        factory.CreateClient().Dispose();

        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient workingAdminClient = _factory.CreateAdminClient();
        await ProductImageSetup.UploadAsync(workingAdminClient, product);

        ProductImage image = Assert.Single(await ProductImageSetup.ImagesAsync(_factory, product));

        using HttpClient adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = workingAdminClient.DefaultRequestHeaders.Authorization;
        adminClient.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, Ecommerce.Application.Abstractions.Auth.Roles.Admin);

        storage.FailDeletes = true;

        // Act
        HttpResponseMessage response = await adminClient.DeleteAsync($"/api/v1/products/{product.Id.Value}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await ProductImageSetup.ImagesAsync(_factory, product));
        Assert.Contains(logs.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains(image.StorageKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task DeleteProduct_ShouldReturnConflict_WhenTheProductHasBeenOrdered()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        User user = UserData.Create();
        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, "BDT");

        await SeedAsync(user, category, keyboard);

        using HttpClient customerClient = _factory.CreateClientForUser(user.Id.Value);
        using HttpClient adminClient = _factory.CreateAdminClient();

        await OrderData.PlaceAsync(customerClient, keyboard, 1);

        // Act
        HttpResponseMessage response = await adminClient.DeleteAsync($"/api/v1/products/{keyboard.Id.Value}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task DeleteProduct_ShouldReturnForbidden_WhenTheUserIsNotAnAdmin()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);

        using HttpClient customerClient = _factory.CreateClientForUser(Guid.NewGuid());

        // Act
        HttpResponseMessage response = await customerClient.DeleteAsync($"/api/v1/products/{keyboard.Id.Value}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeleteProduct_ShouldReturnBadRequest_WhenTheIdIsEmpty()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.DeleteAsync($"/api/v1/products/{Guid.Empty}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Validation.General", problem.Extensions["code"]?.ToString());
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
