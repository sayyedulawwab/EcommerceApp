using System.Net;
using System.Net.Http.Json;
using Ecommerce.API.Controllers.Products;
using Ecommerce.API.Controllers.Shop;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Application.Shop.GetShopContent;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shop;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Shop;

public sealed class OpeningPictureTests
{
    private const string Url = "/api/v1/admin/shop/content";

    private readonly IntegrationTestFactory _factory;

    public OpeningPictureTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetShopContent_ShouldReturnThePictureWithTodaysNamesAndPrices()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        Product keyboard = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();
        ShopImageSetup.Uploaded wide = await ShopImageSetup.UploadAsync(adminClient);
        ShopImageSetup.Uploaded phone = await ShopImageSetup.UploadAsync(adminClient);

        await SaveOkAsync(adminClient, new EditOpeningPictureRequest
        {
            ImageId = wide.Id,
            PhoneImageId = phone.Id,
            Tags = [new EditPriceTagRequest { ProductId = keyboard.Id.Value, X = 12.5m, Y = 0, PhoneX = 100, PhoneY = 50 }]
        });

        // Only the product changes after the save.
        var edit = new EditProductRequest
        {
            Name = "Quiet keyboard",
            Description = "Quiet",
            PriceBdt = 1500,
            PriceUsd = null,
            Quantity = 10,
            ExpectedQuantity = 10,
            CategoryId = keyboard.CategoryId.Value
        };
        HttpResponseMessage edited = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", edit, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);

        using HttpClient anonymousClient = _factory.CreateClient();

        // Act
        ShopContentResponse content = await GetAsync(anonymousClient);

        // Assert
        Assert.NotNull(content.OpeningPicture);
        Assert.Equal(wide.Id, content.OpeningPicture.Image.Id);
        Assert.Equal(wide.Url, content.OpeningPicture.Image.Url.ToString());
        Assert.Equal(phone.Id, content.OpeningPicture.PhoneImage?.Id);

        PriceTagResponse tag = Assert.Single(content.OpeningPicture.Tags);
        Assert.Equal(keyboard.Id.Value, tag.ProductId);
        Assert.Equal("Quiet keyboard", tag.Name);
        Assert.Equal(1500, tag.PriceBdt);
        Assert.Null(tag.PriceUsd);
        Assert.Equal((12.5m, 0m, 100m, 50m), (tag.X, tag.Y, tag.PhoneX, tag.PhoneY));
    }

    [Fact]
    public async Task DeleteProduct_ShouldDropItsTag_AndTheContentCanStillBeSaved()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        Product keyboard = await ProductImageSetup.SeedProductAsync(_factory);
        Product mouse = await ProductImageSetup.SeedProductAsync(_factory, "Mouse");

        using HttpClient adminClient = _factory.CreateAdminClient();
        ShopImageSetup.Uploaded wide = await ShopImageSetup.UploadAsync(adminClient);
        EditOpeningPictureRequest picture = Picture(wide, keyboard, mouse);
        await SaveOkAsync(adminClient, picture);

        // Act
        HttpResponseMessage deleted = await adminClient.DeleteAsync($"/api/v1/products/{keyboard.Id.Value}", TestContext.Current.CancellationToken);
        ShopContentResponse afterDelete = await GetAsync(adminClient);

        // The saved tag of the deleted product can't be sent again; the rest saves as before.
        HttpResponseMessage resent = await SaveAsync(adminClient, picture);
        await SaveOkAsync(adminClient, Picture(wide, mouse));

        // Assert
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal(mouse.Id.Value, Assert.Single(afterDelete.OpeningPicture!.Tags).ProductId);
        Assert.Equal(HttpStatusCode.BadRequest, resent.StatusCode);
        Assert.Equal(["OpeningPicture.Tags[0].ProductId"], await ErrorFieldsAsync(resent));
    }

    [Fact]
    public async Task GetShopContent_ShouldAnswer_WhenStorageIsOff()
    {
        // Arrange
        await using WebApplicationFactory<Program> off = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Provider"] = "" })));

        off.CreateClient().Dispose();
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();
        ShopImageSetup.Uploaded wide = await ShopImageSetup.UploadAsync(adminClient);
        await SaveOkAsync(adminClient, Picture(wide));

        using HttpClient client = off.CreateClient();

        // Act
        ShopContentResponse content = await GetAsync(client);

        // Assert
        Assert.Equal(wide.Id, content.OpeningPicture?.Image.Id);
    }

    [Fact]
    public async Task EditShopContent_ShouldNameEveryMissingPictureAndProduct()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        Product keyboard = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();

        var picture = new EditOpeningPictureRequest
        {
            ImageId = Guid.CreateVersion7(),
            PhoneImageId = Guid.CreateVersion7(),
            Tags =
            [
                new EditPriceTagRequest { ProductId = keyboard.Id.Value, X = 1, Y = 1, PhoneX = 1, PhoneY = 1 },
                new EditPriceTagRequest { ProductId = Guid.CreateVersion7(), X = 1, Y = 1, PhoneX = 1, PhoneY = 1 }
            ]
        };

        // Act
        HttpResponseMessage response = await SaveAsync(adminClient, picture);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            ["OpeningPicture.ImageId", "OpeningPicture.PhoneImageId", "OpeningPicture.Tags[1].ProductId"],
            await ErrorFieldsAsync(response));
        Assert.Null((await GetAsync(adminClient)).OpeningPicture);
    }

    [Fact]
    public async Task EditShopContent_ShouldReturnBadRequest_WhenAProductIsTaggedTwiceOrATagIsNull()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        Product keyboard = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();
        ShopImageSetup.Uploaded wide = await ShopImageSetup.UploadAsync(adminClient);

        // Act
        HttpResponseMessage twice = await SaveAsync(adminClient, Picture(wide, keyboard, keyboard));
        HttpResponseMessage nullTag = await SaveAsync(adminClient, Picture(wide) with { Tags = [null!] });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, twice.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, nullTag.StatusCode);
    }

    // A forgotten field would delete the pictures.
    [Theory]
    [InlineData("""{"name":"a","headline":"a","footerText":"","aboutPage":"","deliveryPage":"","returnsPage":"","version":1}""")]
    [InlineData("""{"name":"a","headline":"a","footerText":"","aboutPage":"","deliveryPage":"","returnsPage":"","version":1,"openingPicture":{"imageId":"019f0000-0000-7000-8000-000000000000","tags":[]}}""")]
    public async Task EditShopContent_ShouldReturnBadRequest_WhenAPictureFieldIsLeftOut(string json)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();
        using var body = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        // Act
        HttpResponseMessage response = await adminClient.PutAsync(Url, body, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditShopContent_ShouldDeleteThePicturesItStopsUsing(bool removeAll)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();
        ShopImageSetup.Uploaded wide = await ShopImageSetup.UploadAsync(adminClient);
        ShopImageSetup.Uploaded phone = await ShopImageSetup.UploadAsync(adminClient);
        ShopImageSetup.Uploaded next = await ShopImageSetup.UploadAsync(adminClient);
        ShopImageSetup.Uploaded neverUsed = await ShopImageSetup.UploadAsync(adminClient);
        await SaveOkAsync(adminClient, Picture(wide) with { PhoneImageId = phone.Id });

        // Act
        await SaveOkAsync(adminClient, removeAll ? null : Picture(next));

        // Assert
        await AssertDeletedAsync(wide);
        await AssertDeletedAsync(phone);
        await AssertKeptAsync(next);
        await AssertKeptAsync(neverUsed);
    }

    [Fact]
    public async Task EditShopContent_ShouldKeepAPicture_WhenItMovesToThePhonePlace()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();
        ShopImageSetup.Uploaded first = await ShopImageSetup.UploadAsync(adminClient);
        ShopImageSetup.Uploaded second = await ShopImageSetup.UploadAsync(adminClient);
        await SaveOkAsync(adminClient, Picture(first));

        // Act
        await SaveOkAsync(adminClient, Picture(second) with { PhoneImageId = first.Id });

        // Assert
        await AssertKeptAsync(first);
        await AssertKeptAsync(second);
    }

    [Fact]
    public async Task EditShopContent_ShouldSave_WhenTheFileCannotBeDeleted()
    {
        // Arrange
        var storage = new HookedFileStorage(_factory.Services.GetRequiredService<IFileStorage>()) { FailDeletes = true };
        await using WebApplicationFactory<Program> failing = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IFileStorage>(storage)));

        using HttpClient adminClient = await CreateAdminClientAsync(failing);
        ShopImageSetup.Uploaded wide = await ShopImageSetup.UploadAsync(adminClient);
        await SaveOkAsync(adminClient, Picture(wide));

        // Act
        await SaveOkAsync(adminClient, null);

        // Assert
        Assert.False(await ShopImageSetup.HasRowAsync(_factory, wide));
        Assert.True(await ShopImageSetup.HasFileAsync(_factory, wide));
    }

    [Fact]
    public async Task EditShopContent_ShouldDeleteNothing_WhenSavingFails()
    {
        // Arrange
        var saves = new FailingSaves();
        await using WebApplicationFactory<Program> failing = CreateHost(saves);

        using HttpClient adminClient = await CreateAdminClientAsync(failing);
        ShopImageSetup.Uploaded wide = await ShopImageSetup.UploadAsync(adminClient);
        await SaveOkAsync(adminClient, Picture(wide));
        uint version = (await GetAsync(adminClient)).Version;
        saves.Fails = true;

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync(Url, Request(version, null), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertKeptAsync(wide);
    }

    // The held save keeps the picture that the other one replaces.
    [Fact]
    public async Task EditShopContent_ShouldReturnChanged_WhenItKeepsAPictureAnotherSaveRemovedMeanwhile()
    {
        // Arrange
        var saves = new HookedSaves();
        await using WebApplicationFactory<Program> hooked = CreateHost(saves);

        using HttpClient slowAdmin = await CreateAdminClientAsync(hooked);
        using HttpClient fastAdmin = _factory.CreateAdminClient();
        ShopImageSetup.Uploaded old = await ShopImageSetup.UploadAsync(fastAdmin);
        ShopImageSetup.Uploaded replacement = await ShopImageSetup.UploadAsync(fastAdmin);
        await SaveOkAsync(fastAdmin, Picture(old));
        uint version = (await GetAsync(fastAdmin)).Version;

        saves.BeforeSave = async () => await fastAdmin.PutAsJsonAsync(Url, Request(version, Picture(replacement)), TestContext.Current.CancellationToken);

        // Act
        HttpResponseMessage response = await slowAdmin.PutAsJsonAsync(Url, Request(version, Picture(old)), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, saves.Response?.StatusCode);
        await AssertChangedAsync(response);
        Assert.Equal(replacement.Id, (await GetAsync(fastAdmin)).OpeningPicture?.Image.Id);
        await AssertDeletedAsync(old);
        await AssertKeptAsync(replacement);
    }

    // The held save replaces the picture that the other one keeps.
    [Fact]
    public async Task EditShopContent_ShouldDeleteNothing_WhenItLosesToASaveThatKeptThePicture()
    {
        // Arrange
        var saves = new HookedSaves();
        await using WebApplicationFactory<Program> hooked = CreateHost(saves);

        using HttpClient slowAdmin = await CreateAdminClientAsync(hooked);
        using HttpClient fastAdmin = _factory.CreateAdminClient();
        ShopImageSetup.Uploaded old = await ShopImageSetup.UploadAsync(fastAdmin);
        ShopImageSetup.Uploaded replacement = await ShopImageSetup.UploadAsync(fastAdmin);
        await SaveOkAsync(fastAdmin, Picture(old));
        uint version = (await GetAsync(fastAdmin)).Version;

        saves.BeforeSave = async () => await fastAdmin.PutAsJsonAsync(Url, Request(version, Picture(old)) with { Name = "Fast" }, TestContext.Current.CancellationToken);

        // Act
        HttpResponseMessage response = await slowAdmin.PutAsJsonAsync(Url, Request(version, Picture(replacement)), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, saves.Response?.StatusCode);
        await AssertChangedAsync(response);
        Assert.Equal(old.Id, (await GetAsync(fastAdmin)).OpeningPicture?.Image.Id);
        await AssertKeptAsync(old);
        await AssertKeptAsync(replacement);
    }

    // The other save lands between the held request's look at the pictures and its read of the content.
    [Fact]
    public async Task EditShopContent_ShouldReturnChanged_NotAMissingPicture_WhenTheRemovalLandsBeforeTheContentIsRead()
    {
        // Arrange
        var reads = new RacingReads { Table = "shop_content" };
        await using WebApplicationFactory<Program> hooked = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(reads))));

        using HttpClient slowAdmin = await CreateAdminClientAsync(hooked);
        using HttpClient fastAdmin = _factory.CreateAdminClient();
        ShopImageSetup.Uploaded old = await ShopImageSetup.UploadAsync(fastAdmin);
        await SaveOkAsync(fastAdmin, Picture(old));
        uint version = (await GetAsync(fastAdmin)).Version;
        bool raced = false;

        reads.BeforeRead = async () =>
        {
            await SaveOkAsync(fastAdmin, null);
            raced = true;
        };

        // Act
        HttpResponseMessage response = await slowAdmin.PutAsJsonAsync(Url, Request(version, Picture(old)), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(raced);
        await AssertChangedAsync(response);
        await AssertDeletedAsync(old);
    }

    private static EditOpeningPictureRequest Picture(ShopImageSetup.Uploaded image, params Product[] tagged)
    {
        return new EditOpeningPictureRequest
        {
            ImageId = image.Id,
            PhoneImageId = null,
            Tags = [.. tagged.Select(product => new EditPriceTagRequest { ProductId = product.Id.Value, X = 10, Y = 20 })]
        };
    }

    private static EditShopContentRequest Request(uint version, EditOpeningPictureRequest? picture)
    {
        return new EditShopContentRequest
        {
            Name = "New name",
            Headline = "New headline",
            FooterText = "",
            AboutPage = "",
            DeliveryPage = "",
            ReturnsPage = "",
            Version = version,
            OpeningPicture = picture
        };
    }

    // Opens the content and saves it with the picture.
    private static async Task<HttpResponseMessage> SaveAsync(HttpClient adminClient, EditOpeningPictureRequest? picture)
    {
        uint version = (await GetAsync(adminClient)).Version;

        return await adminClient.PutAsJsonAsync(Url, Request(version, picture), TestContext.Current.CancellationToken);
    }

    private static async Task SaveOkAsync(HttpClient adminClient, EditOpeningPictureRequest? picture)
    {
        using HttpResponseMessage response = await SaveAsync(adminClient, picture);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<ShopContentResponse> GetAsync(HttpClient client)
    {
        ShopContentResponse? content = await client.GetFromJsonAsync<ShopContentResponse>("/api/v1/shop/content", TestContext.Current.CancellationToken);

        Assert.NotNull(content);

        return content;
    }

    private static async Task<List<string>> ErrorFieldsAsync(HttpResponseMessage response)
    {
        ValidationBody? body = await response.Content.ReadFromJsonAsync<ValidationBody>(TestContext.Current.CancellationToken);

        Assert.NotNull(body);

        return [.. body.Errors.Select(error => error.Code)];
    }

    private static async Task AssertChangedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Content.Changed", problem.Extensions["code"]?.ToString());
    }

    private async Task AssertKeptAsync(ShopImageSetup.Uploaded image)
    {
        Assert.True(await ShopImageSetup.HasRowAsync(_factory, image));
        Assert.True(await ShopImageSetup.HasFileAsync(_factory, image));
    }

    private async Task AssertDeletedAsync(ShopImageSetup.Uploaded image)
    {
        Assert.False(await ShopImageSetup.HasRowAsync(_factory, image));
        Assert.False(await ShopImageSetup.HasFileAsync(_factory, image));
    }

    private WebApplicationFactory<Program> CreateHost(Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor interceptor)
    {
        return _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(interceptor))));
    }

    // Starting a host seeds development data into an empty database: start it, then reset.
    private async Task<HttpClient> CreateAdminClientAsync(WebApplicationFactory<Program> host)
    {
        HttpClient client = host.CreateClient();
        await _factory.ResetDatabaseAsync();

        client.DefaultRequestHeaders.Add("Authorization", TestAuthenticationHandler.AuthenticationScheme);
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, Roles.Admin);

        return client;
    }

    private sealed record ValidationBody(List<FieldError> Errors);

    private sealed record FieldError(string Code, string Detail);
}
