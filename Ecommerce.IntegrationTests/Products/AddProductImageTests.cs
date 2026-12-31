using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Application.Products;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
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

public sealed class AddProductImageTests
{
    private readonly IntegrationTestFactory _factory;

    public AddProductImageTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("jpeg", "image/jpeg")]
    [InlineData("png", "image/png")]
    [InlineData("webp", "image/webp")]
    public async Task AddProductImage_ShouldStoreIt_WhenTheFileIsAPicture(string kind, string contentType)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        byte[] file = kind switch
        {
            "jpeg" => ImageData.Jpeg(),
            "png" => ImageData.Png(),
            _ => ImageData.Webp()
        };

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act: the name and the content type sent don't match the bytes, and don't count.
        using MultipartFormDataContent form = ImageData.Form(file, fileName: "notes.txt", contentType: "text/plain");
        HttpResponseMessage response = await adminClient.PostAsync($"/api/v1/products/{product.Id.Value}/images", form, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        ProductImageSetup.Uploaded? uploaded = await response.Content.ReadFromJsonAsync<ProductImageSetup.Uploaded>(TestContext.Current.CancellationToken);
        ProductImage image = Assert.Single(await ProductImageSetup.ImagesAsync(_factory, product));

        Assert.NotNull(uploaded);
        Assert.Equal(image.Id.Value, uploaded.Id);
        Assert.Equal($"/api/v1/product-images/{image.Id.Value}", uploaded.Url);
        Assert.Equal(contentType, image.ContentType.ContentType);
        Assert.Equal(file.Length, image.SizeInBytes);
        Assert.Equal(1, image.Position);
        Assert.Equal(image.StorageKey, Assert.Single(await ProductImageSetup.FilesAsync(_factory, product)));
    }

    [Fact]
    public async Task AddProductImage_ShouldStoreIt_WhenTheFileIsExactlyFiveMegabytes()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png(ProductImage.MaxSizeInBytes));

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task AddProductImage_ShouldNotChangeTheProduct_WhenItSucceeds()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();

        uint before = await ReadProductVersionAsync(product);

        // Act
        await ProductImageSetup.UploadAsync(adminClient, product);

        // Assert: the concurrency token is the same, so an order placed at the same moment doesn't conflict.
        Assert.Equal(before, await ReadProductVersionAsync(product));
    }

    [Fact]
    public async Task AddProductImage_ShouldShowInTheNextSearch_WhenTheSearchWasCached()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();

        await adminClient.GetStringAsync("/api/v1/products", TestContext.Current.CancellationToken);

        // Act
        ProductImageSetup.Uploaded uploaded = await ProductImageSetup.UploadAsync(adminClient, product);

        // Assert
        string search = await adminClient.GetStringAsync("/api/v1/products", TestContext.Current.CancellationToken);

        Assert.Contains($"\"url\":\"{uploaded.Url}\"", search, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("text")]
    [InlineData("empty")]
    [InlineData("missing")]
    public async Task AddProductImage_ShouldReturnBadRequest_WhenThereIsNoPicture(string kind)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();

        using MultipartFormDataContent form = kind switch
        {
            "text" => ImageData.Form("just some text"u8.ToArray()),
            "empty" => ImageData.Form([]),
            _ => ImageData.Form(ImageData.Png(), fieldName: "photo")
        };

        // Act
        HttpResponseMessage response = await adminClient.PostAsync($"/api/v1/products/{product.Id.Value}/images", form, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Contains("\"code\":\"Validation.General\"", body, StringComparison.Ordinal);
        Assert.Contains("\"code\":\"File\"", body, StringComparison.Ordinal);
        Assert.Empty(await ProductImageSetup.ImagesAsync(_factory, product));
        Assert.Empty(await ProductImageSetup.FilesAsync(_factory, product));
    }

    [Theory]
    [InlineData("--x\r\nContent-Disposition: form-data; name=\"file\"")]
    [InlineData("--x\r\nsecret-name.png\r\n\r\n")]
    public async Task AddProductImage_ShouldReturnBadRequestAndLogWhy_WhenTheFormIsBroken(string body)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        (WebApplicationFactory<Program> factory, _, CapturingLoggerProvider logs) = await CreateHookedFactoryAsync();
        await using WebApplicationFactory<Program> host = factory;

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = CreateAdminClient(host);

        using var content = new StringContent(body);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=x");

        // Act
        HttpResponseMessage response = await adminClient.PostAsync($"/api/v1/products/{product.Id.Value}/images", content, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Request.InvalidBody", await CodeAsync(response));
        Assert.Contains(logs.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.StartsWith("Could not read the form", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Entries, entry => $"{entry.Message} {entry.Exception}".Contains("secret-name", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AddProductImage_ShouldReturnContentTooLarge_WhenTheFileIsOverFiveMegabytes()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png(ProductImage.MaxSizeInBytes + 1));

        // Assert
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("ProductImage.TooLarge", await CodeAsync(response));
        Assert.Empty(await ProductImageSetup.ImagesAsync(_factory, product));
        Assert.Empty(await ProductImageSetup.FilesAsync(_factory, product));
    }

    [Fact]
    public async Task AddProductImage_ShouldReturnNotFound_WhenTheProductDoesNotExist()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(adminClient, Guid.CreateVersion7(), ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Product.NotFound", await CodeAsync(response));
    }

    [Fact]
    public async Task AddProductImage_ShouldReturnConflict_WhenTheProductHasFivePictures()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();

        await UploadManyAsync(adminClient, product, 5);

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("ProductImage.LimitReached", await CodeAsync(response));
        Assert.Equal(5, (await ProductImageSetup.ImagesAsync(_factory, product)).Count);
        Assert.Equal(5, (await ProductImageSetup.FilesAsync(_factory, product)).Count);
    }

    [Theory]
    [InlineData(4, "ProductImage.LimitReached")]
    [InlineData(2, "ProductImage.PositionTaken")]
    public async Task AddProductImage_ShouldSaveOnlyOne_WhenTwoUploadsTakeTheSamePlace(int already, string code)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        (WebApplicationFactory<Program> factory, HookedFileStorage storage, _) = await CreateHookedFactoryAsync();
        await using WebApplicationFactory<Program> host = factory;

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = CreateAdminClient(host);

        await UploadManyAsync(adminClient, product, already);

        // Both uploads have chosen their place before either saves its row.
        var bothStored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int stored = 0;

        storage.AfterSave = () =>
        {
            if (Interlocked.Increment(ref stored) == 2)
            {
                bothStored.SetResult();
            }

            return bothStored.Task.WaitAsync(TimeSpan.FromSeconds(30));
        };

        // Act
        HttpResponseMessage[] responses = await Task.WhenAll(
            ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png()),
            ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png()));

        // Assert
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);

        HttpResponseMessage loser = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);

        Assert.Equal(code, await CodeAsync(loser));

        List<ProductImage> images = await ProductImageSetup.ImagesAsync(_factory, product);

        Assert.Equal(already + 1, images.Count);
        Assert.Equal(
            images.Select(image => image.StorageKey).Order(StringComparer.Ordinal),
            (await ProductImageSetup.FilesAsync(_factory, product)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AddProductImage_ShouldDeleteTheFile_WhenTheProductIsDeletedBeforeTheRowIsSaved()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        (WebApplicationFactory<Program> factory, HookedFileStorage storage, _) = await CreateHookedFactoryAsync();
        await using WebApplicationFactory<Program> host = factory;

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        storage.AfterSave = () => _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>()
            .Products.Where(candidate => candidate.Id == product.Id).ExecuteDeleteAsync());

        using HttpClient adminClient = CreateAdminClient(host);

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await ProductImageSetup.FilesAsync(_factory, product));
    }

    [Theory]
    [InlineData(false, HttpStatusCode.ServiceUnavailable)]
    [InlineData(true, HttpStatusCode.InternalServerError)]
    public async Task AddProductImage_ShouldDeleteTheFile_WhenStorageStoredItButTheSaveFails(bool throws, HttpStatusCode expected)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        (WebApplicationFactory<Program> factory, HookedFileStorage storage, _) = await CreateHookedFactoryAsync();
        await using WebApplicationFactory<Program> host = factory;

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        if (throws)
        {
            storage.AfterSave = () => throw new IOException("The answer was lost.");
        }
        else
        {
            storage.SaveResult = Result.Failure(FileStorageErrors.Unavailable);
        }

        using HttpClient adminClient = CreateAdminClient(host);

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png());

        // Assert
        Assert.Equal(expected, response.StatusCode);
        Assert.Empty(await ProductImageSetup.ImagesAsync(_factory, product));
        Assert.Empty(await ProductImageSetup.FilesAsync(_factory, product));
    }

    [Fact]
    public async Task AddProductImage_ShouldStillSaveTheRow_WhenTheClientLeavesAfterTheFileIsStored()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        (WebApplicationFactory<Program> factory, HookedFileStorage storage, _) = await CreateHookedFactoryAsync();
        await using WebApplicationFactory<Program> host = factory;

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = CreateAdminClient(host);

        // Cached before the upload.
        await adminClient.GetStringAsync("/api/v1/products", TestContext.Current.CancellationToken);

        using var client = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        storage.AfterSave = () => client.CancelAsync();

        using MultipartFormDataContent form = ImageData.Form(ImageData.Png());

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            adminClient.PostAsync($"/api/v1/products/{product.Id.Value}/images", form, client.Token));

        // Assert: the server goes on without the client.
        string search = string.Empty;

        for (int i = 0; i < 100 && !search.Contains("/api/v1/product-images/", StringComparison.Ordinal); i++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);

            search = await adminClient.GetStringAsync("/api/v1/products", TestContext.Current.CancellationToken);
        }

        ProductImage image = Assert.Single(await ProductImageSetup.ImagesAsync(_factory, product));

        Assert.Equal(image.StorageKey, Assert.Single(await ProductImageSetup.FilesAsync(_factory, product)));
        Assert.Contains($"/api/v1/product-images/{image.Id.Value}", search, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddProductImage_ShouldSucceed_WhenTheRowIsCommittedButTheAnswerIsLost()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        var saves = new FailingSaves { Commits = true };

        (WebApplicationFactory<Program> factory, _, _) = await CreateHookedFactoryAsync(saves);
        await using WebApplicationFactory<Program> host = factory;

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = CreateAdminClient(host);

        saves.Fails = true;

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        ProductImage image = Assert.Single(await ProductImageSetup.ImagesAsync(_factory, product));

        Assert.Equal(image.StorageKey, Assert.Single(await ProductImageSetup.FilesAsync(_factory, product)));
    }

    [Fact]
    public async Task AddProductImage_ShouldDeleteTheFile_WhenSavingTheRowFailsAndThereIsNoRow()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        var saves = new FailingSaves();

        (WebApplicationFactory<Program> factory, _, _) = await CreateHookedFactoryAsync(saves);
        await using WebApplicationFactory<Program> host = factory;

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = CreateAdminClient(host);

        saves.Fails = true;

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(await ProductImageSetup.ImagesAsync(_factory, product));
        Assert.Empty(await ProductImageSetup.FilesAsync(_factory, product));
    }

    [Fact]
    public async Task AddProductImage_ShouldKeepTheFileAndLogTheKey_WhenTheDatabaseCannotSayWhetherTheRowWasSaved()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        var saves = new FailingSaves { Commits = true, StaysDown = true };

        (WebApplicationFactory<Program> factory, _, CapturingLoggerProvider logs) = await CreateHookedFactoryAsync(saves);
        await using WebApplicationFactory<Program> host = factory;

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = CreateAdminClient(host);

        saves.Fails = true;

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

        string key = Assert.Single(await ProductImageSetup.FilesAsync(_factory, product));

        Assert.Contains(logs.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains(key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AddProductImage_ShouldLogTheKey_WhenTheFileCannotBeDeletedAfterAFailedSave()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        (WebApplicationFactory<Program> factory, HookedFileStorage storage, CapturingLoggerProvider logs) = await CreateHookedFactoryAsync();
        await using WebApplicationFactory<Program> host = factory;

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        storage.FailDeletes = true;
        storage.AfterSave = () => _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>()
            .Products.Where(candidate => candidate.Id == product.Id).ExecuteDeleteAsync());

        using HttpClient adminClient = CreateAdminClient(host);

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        string key = Assert.Single(await ProductImageSetup.FilesAsync(_factory, product));

        Assert.Contains(logs.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains(key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AddProductImage_ShouldReturnUnauthorized_WhenNotSignedIn()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient anonymousClient = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(anonymousClient, Guid.CreateVersion7(), ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AddProductImage_ShouldReturnForbidden_WhenTheUserIsNotAnAdmin()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient customerClient = _factory.CreateClientForUser(Guid.NewGuid());

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(customerClient, product.Id.Value, ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await ProductImageSetup.ImagesAsync(_factory, product));
    }

    // The concurrency token: PostgreSQL's xmin, which changes with every write of the row.
    private Task<uint> ReadProductVersionAsync(Product product)
    {
        return _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Products
            .Where(candidate => candidate.Id == product.Id)
            .Select(candidate => EF.Property<uint>(candidate, "Version"))
            .SingleAsync());
    }

    private static async Task UploadManyAsync(HttpClient adminClient, Product product, int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ProductImageSetup.UploadAsync(adminClient, product);
        }
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);

        Assert.NotNull(problem);

        return problem.Extensions["code"]?.ToString();
    }

    private static HttpClient CreateAdminClient(WebApplicationFactory<Program> factory)
    {
        HttpClient client = factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(TestAuthenticationHandler.AuthenticationScheme);
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, Ecommerce.Application.Abstractions.Auth.Roles.Admin);

        return client;
    }

    // A started host whose file storage is the real one with hooks.
    private async Task<(WebApplicationFactory<Program> Factory, HookedFileStorage Storage, CapturingLoggerProvider Logs)> CreateHookedFactoryAsync(FailingSaves? saves = null)
    {
        var storage = new HookedFileStorage(_factory.Services.GetRequiredService<IFileStorage>());
        var logs = new CapturingLoggerProvider();

        WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IFileStorage>(storage);

                if (saves is not null)
                {
                    services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(saves));
                }
            });
        });

        // Starting a host seeds development data into an empty database: start it, then reset.
        factory.CreateClient().Dispose();

        await _factory.ResetDatabaseAsync();

        return (factory, storage, logs);
    }
}
