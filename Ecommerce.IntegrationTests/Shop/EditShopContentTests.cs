using System.Net;
using System.Net.Http.Json;
using Ecommerce.API.Controllers;
using Ecommerce.API.Controllers.Shop;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Application.Exceptions;
using Ecommerce.Application.Shop.GetShopContent;
using Ecommerce.Domain.Shop;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Ecommerce.IntegrationTests.Shop;

public sealed class EditShopContentTests
{
    private const string Url = "/api/v1/admin/shop/content";

    private readonly IntegrationTestFactory _factory;

    public EditShopContentTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task EditShopContent_ShouldSaveTheTextAsTyped_WhenTheVersionIsCurrent()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();
        ShopContentResponse opened = await GetAsync(adminClient);

        const string Markdown = "  # Delivery\r\n\r\n- <b>not turned into HTML</b>\n";
        EditShopContentRequest request = CreateRequest(opened.Version) with { FooterText = "", DeliveryPage = Markdown };

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync(Url, request, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        IdResponse? body = await response.Content.ReadFromJsonAsync<IdResponse>(TestContext.Current.CancellationToken);
        Assert.NotNull(body);
        Assert.Equal(ShopContentId.Only.Value, body.Id);

        ShopContentResponse saved = await GetAsync(adminClient);

        Assert.Equal("New name", saved.Name);
        Assert.Equal("New headline", saved.Headline);
        Assert.Equal("", saved.FooterText);
        Assert.Equal("New about", saved.AboutPage);
        Assert.Equal(Markdown, saved.DeliveryPage);
        Assert.Equal("New returns", saved.ReturnsPage);
        Assert.NotEqual(opened.Version, saved.Version);
        Assert.NotNull((await FindAsync()).UpdatedOnUtc);
    }

    [Fact]
    public async Task EditShopContent_ShouldReturnChanged_WhenSomeoneSavedSinceItWasOpened()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient firstAdmin = _factory.CreateAdminClient();
        using HttpClient secondAdmin = _factory.CreateAdminClient();
        ShopContentResponse opened = await GetAsync(firstAdmin);

        // Act
        HttpResponseMessage first = await firstAdmin.PutAsJsonAsync(Url, CreateRequest(opened.Version) with { Name = "First" }, cancellationToken: TestContext.Current.CancellationToken);
        HttpResponseMessage second = await secondAdmin.PutAsJsonAsync(Url, CreateRequest(opened.Version) with { Name = "Second" }, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        await AssertChangedAsync(second);
        Assert.Equal("First", (await FindAsync()).Name.Value);
    }

    // The first save is held after it has read the content, while the second runs from start to end.
    [Fact]
    public async Task EditShopContent_ShouldReturnChanged_WhenAnotherSaveLandsBetweenItsReadAndItsSave()
    {
        // Arrange
        var saves = new HookedSaves();
        await using WebApplicationFactory<Program> hooked = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(saves))));

        // Starting a host seeds development data into an empty database: start it, then reset.
        hooked.CreateClient().Dispose();
        await _factory.ResetDatabaseAsync();

        using HttpClient slowAdmin = hooked.CreateClient();
        slowAdmin.DefaultRequestHeaders.Add("Authorization", TestAuthenticationHandler.AuthenticationScheme);
        slowAdmin.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, Roles.Admin);
        using HttpClient fastAdmin = _factory.CreateAdminClient();

        ShopContentResponse opened = await GetAsync(fastAdmin);
        saves.BeforeSave = async () => await fastAdmin.PutAsJsonAsync(Url, CreateRequest(opened.Version) with { Name = "Fast" }, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        HttpResponseMessage response = await slowAdmin.PutAsJsonAsync(Url, CreateRequest(opened.Version) with { Name = "Slow" }, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, saves.Response?.StatusCode);
        await AssertChangedAsync(response);
        Assert.Equal("Fast", (await FindAsync()).Name.Value);
    }

    [Fact]
    public async Task EditShopContent_ShouldReturnBadRequest_WhenARequiredTextIsMissingOrTooLong()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();
        ShopContentResponse opened = await GetAsync(adminClient);

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync(Url, CreateRequest(opened.Version) with { Name = new string('a', 61), Headline = "" }, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Bondor", (await FindAsync()).Name.Value);
    }

    [Fact]
    public async Task EditShopContent_ShouldReturnForbidden_WhenTheUserIsACustomer()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        HttpResponseMessage response = await _factory.Client.PutAsJsonAsync(Url, CreateRequest(1), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Bondor", (await FindAsync()).Name.Value);
    }

    [Fact]
    public async Task EditShopContent_ShouldReturnUnauthorized_WhenNotSignedIn()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync(Url, CreateRequest(1), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ShopContent_ShouldRefuseASecondRow_WhateverItsId()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        ShopContent content = await FindAsync();

        // Act and assert: through the model, which always uses the one id.
        await Assert.ThrowsAsync<UniqueConstraintException>(() => _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(ShopContent.Create(content.Name, content.Headline, content.FooterText, content.AboutPage, content.DeliveryPage, content.ReturnsPage, content.CreatedOnUtc));
            await db.SaveChangesAsync();
        }));

        // By hand, with another id, which the model can't write.
        PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlRawAsync(
                """
                INSERT INTO shop_content (id, name, headline, footer_text, about_page, delivery_page, returns_page, created_on_utc)
                VALUES (gen_random_uuid(), 'Other', 'Other', '', '', '', '', now())
                """)));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
    }

    private static EditShopContentRequest CreateRequest(uint version)
    {
        return new EditShopContentRequest
        {
            Name = "New name",
            Headline = "New headline",
            FooterText = "New footer",
            AboutPage = "New about",
            DeliveryPage = "New delivery",
            ReturnsPage = "New returns",
            Version = version
        };
    }

    private static async Task<ShopContentResponse> GetAsync(HttpClient client)
    {
        ShopContentResponse? content = await client.GetFromJsonAsync<ShopContentResponse>("/api/v1/shop/content", TestContext.Current.CancellationToken);

        Assert.NotNull(content);

        return content;
    }

    private static async Task AssertChangedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Content.Changed", problem.Extensions["code"]?.ToString());
    }

    private Task<ShopContent> FindAsync()
    {
        return _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().ShopContent.AsNoTracking().SingleAsync());
    }
}
