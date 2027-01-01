using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Azure.Storage.Blobs;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Application.Shop.GetShopContent;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ecommerce.IntegrationTests.SampleData;

public sealed class SampleCatalogSeedingTests
{
    private readonly IntegrationTestFactory _factory;

    public SampleCatalogSeedingTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Startup_ShouldFillTheEmptyShopOnce_WhenSeedingIsOnInProduction()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        await using (WebApplicationFactory<Program> first = CreateSeedingFactory())
        {
            first.CreateClient().Dispose();
        }

        await using WebApplicationFactory<Program> restarted = CreateSeedingFactory();
        using HttpClient client = restarted.CreateClient();

        // Assert
        Counts counts = await CountAsync();
        Assert.Equal(new Counts(Categories: 12, Products: 48, Pictures: 48, Users: 0), counts);

        PagedResponse<ListedProduct>? page = await client.GetFromJsonAsync<PagedResponse<ListedProduct>>(
            "/api/v1/products?pageSize=12", TestContext.Current.CancellationToken);
        Assert.NotNull(page);
        Assert.Equal(48, page.TotalCount);

        ListedImage image = Assert.Single(page.Items[0].Images);
        using HttpResponseMessage picture = await client.GetAsync(image.Url, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, picture.StatusCode);
        Assert.Equal("image/webp", picture.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Startup_ShouldGiveTheShopItsOpeningPicture_WhenItSeedsTheCatalog()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        await using WebApplicationFactory<Program> factory = CreateSeedingFactory();
        using HttpClient client = factory.CreateClient();

        // Assert
        ShopContentResponse? content = await client.GetFromJsonAsync<ShopContentResponse>("/api/v1/shop/content", TestContext.Current.CancellationToken);
        Assert.NotNull(content?.OpeningPicture?.PhoneImage);
        Assert.Equal(["Ash accent chair", "Natural edge side table", "Two-tone planter"], content.OpeningPicture.Tags.Select(tag => tag.Name));
        Assert.Equal("Bondor", content.Name);

        foreach (Uri url in new[] { content.OpeningPicture.Image.Url, content.OpeningPicture.PhoneImage.Url })
        {
            using HttpResponseMessage picture = await client.GetAsync(url, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, picture.StatusCode);
        }
    }

    [Theory]
    [InlineData(49)]
    [InlineData(50)]
    public async Task Startup_ShouldSeedWithoutAnOpeningPicture_WhenStorageDoesNotTakeIt(int failingSave)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        var storage = new HookedFileStorage(_factory.Services.GetRequiredService<IFileStorage>());
        int saves = 0;
        storage.AfterSave = () =>
        {
            if (++saves == failingSave)
            {
                storage.SaveResult = Ecommerce.Domain.Abstractions.Result.Failure(FileStorageErrors.Unavailable);
            }

            return Task.CompletedTask;
        };

        // Act
        await using WebApplicationFactory<Program> factory = CreateSeedingFactory(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IFileStorage>(storage)));
        factory.CreateClient().Dispose();

        // Assert
        Assert.Equal(new Counts(Categories: 12, Products: 48, Pictures: 48, Users: 0), await CountAsync());
        Assert.Equal(0, await ShopImageSetup.CountAsync(_factory));
    }

    [Fact]
    public async Task Startup_ShouldKeepTheShopsOwnOpeningPicture()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();
        ShopImageSetup.Uploaded own = await ShopImageSetup.UploadAsync(adminClient);
        await _factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Database
            .ExecuteSqlAsync($"UPDATE shop_content SET opening_image_id = {own.Id}"));

        // Act
        await using WebApplicationFactory<Program> factory = CreateSeedingFactory();
        using HttpClient client = factory.CreateClient();

        // Assert
        ShopContentResponse? content = await client.GetFromJsonAsync<ShopContentResponse>("/api/v1/shop/content", TestContext.Current.CancellationToken);
        Assert.Equal(own.Id, content?.OpeningPicture?.Image.Id);
        Assert.Empty(content!.OpeningPicture!.Tags);
        Assert.Equal(1, await ShopImageSetup.CountAsync(_factory));
    }

    [Fact]
    public async Task Startup_ShouldChangeNothing_WhenThereIsAlreadyAProduct()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        await ProductImageSetup.SeedProductAsync(_factory);

        // Act
        await using WebApplicationFactory<Program> factory = CreateSeedingFactory();
        factory.CreateClient().Dispose();

        // Assert
        Assert.Equal(new Counts(Categories: 1, Products: 1, Pictures: 0, Users: 0), await CountAsync());
    }

    [Fact]
    public async Task Startup_ShouldPutTheProductsIntoAnExistingCategory_WhenOneHasTheSameName()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        Category kitchen = CategoryData.Create("Kitchen", "OWN");

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(kitchen);
            await db.SaveChangesAsync();
        });

        // Act
        await using WebApplicationFactory<Program> factory = CreateSeedingFactory();
        factory.CreateClient().Dispose();

        // Assert
        Assert.Equal(new Counts(Categories: 12, Products: 48, Pictures: 48, Users: 0), await CountAsync());
        int inKitchen = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Products.CountAsync(product => product.CategoryId == kitchen.Id));
        Assert.Equal(4, inKitchen);
    }

    [Fact]
    public async Task Startup_ShouldSeedTheProductsWithoutPictures_WhenStorageIsOff()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        using var logs = new CapturingLoggerProvider();

        // Act
        await using WebApplicationFactory<Program> factory = CreateSeedingFactory(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Provider"] = "" }));
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
        });
        factory.CreateClient().Dispose();

        // Assert
        Assert.Equal(new Counts(Categories: 12, Products: 48, Pictures: 0, Users: 0), await CountAsync());
        Assert.Single(logs.Entries, entry =>
            entry.Level == LogLevel.Warning && entry.Message.Contains("0 of 48", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Startup_ShouldKeepTheProductsAndThePicturesSavedSoFar_WhenStorageGoesAway()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        var storage = new HookedFileStorage(_factory.Services.GetRequiredService<IFileStorage>());
        int saves = 0;
        storage.AfterSave = () =>
        {
            if (++saves == 11)
            {
                storage.SaveResult = Ecommerce.Domain.Abstractions.Result.Failure(FileStorageErrors.Unavailable);
            }

            return Task.CompletedTask;
        };

        // Act
        await using WebApplicationFactory<Program> factory = CreateSeedingFactory(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IFileStorage>(storage)));
        factory.CreateClient().Dispose();

        // Assert
        Assert.Equal(new Counts(Categories: 12, Products: 48, Pictures: 10, Users: 0), await CountAsync());
        Assert.Equal(11, saves);
    }

    // What the storage client throws when the time limit cuts a save off: the first one, or the second one after
    // it had retried. The hook throws it in place of a 20 s wait.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Startup_ShouldKeepTheProducts_WhenASaveIsCutOffByTheTimeLimit(bool retried)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        using var logs = new CapturingLoggerProvider();
        Exception cutOff = retried ? new AggregateException(new OperationCanceledException()) : new OperationCanceledException();
        var storage = new HookedFileStorage(_factory.Services.GetRequiredService<IFileStorage>())
        {
            AfterSave = () => Task.FromException(cutOff)
        };

        // Act
        await using WebApplicationFactory<Program> factory = CreateSeedingFactory(builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
            builder.ConfigureTestServices(services => services.AddSingleton<IFileStorage>(storage));
        });
        factory.CreateClient().Dispose();

        // Assert
        Assert.Equal(new Counts(Categories: 12, Products: 48, Pictures: 0, Users: 0), await CountAsync());
        Assert.DoesNotContain(logs.Entries, entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task Startup_ShouldStartAndSaveNothing_WhenSavingFails_AndSeedOnTheNextStart()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        var saves = new FailingSaves { Fails = true };
        using var logs = new CapturingLoggerProvider();

        // Act
        await using (WebApplicationFactory<Program> failing = CreateSeedingFactory(builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
            builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(saves)));
        }))
        {
            using HttpClient client = failing.CreateClient();
            using HttpResponseMessage health = await client.GetAsync("/health", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        }

        Counts afterFailure = await CountAsync();

        await using WebApplicationFactory<Program> restarted = CreateSeedingFactory();
        restarted.CreateClient().Dispose();

        // Assert
        Assert.Equal(new Counts(Categories: 0, Products: 0, Pictures: 0, Users: 0), afterFailure);
        Assert.Single(logs.Entries, entry => entry.Level == LogLevel.Error);
        Assert.Equal(new Counts(Categories: 12, Products: 48, Pictures: 48, Users: 0), await CountAsync());
    }

    // A setup mistake, such as this or a wrong key, is not an outage: nothing is kept, so fixing it is enough.
    [Fact]
    public async Task Startup_ShouldStartAndSaveNothing_WhenTheStorageContainerIsMissing()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        using var logs = new CapturingLoggerProvider();

        // Act
        await using WebApplicationFactory<Program> factory = CreateSeedingFactory(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Azure:Container"] = "no-such-container" }));
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
        });
        using HttpClient client = factory.CreateClient();
        using HttpResponseMessage health = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(new Counts(Categories: 0, Products: 0, Pictures: 0, Users: 0), await CountAsync());
        Assert.Single(logs.Entries, entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task Startup_ShouldSeedOnceWithoutWaiting_WhenTwoInstancesStartAtOnce()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        var storage = new HookedFileStorage(_factory.Services.GetRequiredService<IFileStorage>());
        var seeding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        storage.AfterSave = async () =>
        {
            seeding.TrySetResult();
            await release.Task;
        };

        await using WebApplicationFactory<Program> first = CreateSeedingFactory(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IFileStorage>(storage)));
        await using WebApplicationFactory<Program> second = CreateSeedingFactory();

        // Act
        var firstStart = Task.Run(() => first.CreateClient().Dispose(), TestContext.Current.CancellationToken);
        await seeding.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // The first instance holds its transaction open: the second one must start all the same.
        await Task.Run(() => second.CreateClient().Dispose(), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        Counts whileTheFirstSeeds = await CountAsync();

        release.SetResult();
        await firstStart;

        // Assert
        Assert.Equal(new Counts(Categories: 0, Products: 0, Pictures: 0, Users: 0), whileTheFirstSeeds);
        Assert.Equal(new Counts(Categories: 12, Products: 48, Pictures: 48, Users: 0), await CountAsync());
    }

    // A host as the server runs it: Production, seeding on, the same database, Redis and storage.
    private WebApplicationFactory<Program> CreateSeedingFactory(Action<IWebHostBuilder>? configure = null)
    {
        BlobContainerClient container = _factory.Services.GetRequiredService<BlobContainerClient>();

        return _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SampleData:SeedCatalog"] = "true",
                ["Jwt:Issuer"] = "Ecommerce",
                ["Jwt:Audience"] = "Ecommerce",
                ["Jwt:SecretKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
                ["Storage:Azure:Container"] = container.Name
            }));
            configure?.Invoke(builder);
        });
    }

    private Task<Counts> CountAsync()
    {
        return _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();

            return new Counts(
                await db.Categories.CountAsync(),
                await db.Products.CountAsync(),
                await db.ProductImages.CountAsync(),
                await db.Users.CountAsync());
        });
    }

    private sealed record Counts(int Categories, int Products, int Pictures, int Users);

    private sealed record ListedProduct(string Name, List<ListedImage> Images);

    private sealed record ListedImage(string Url);
}
