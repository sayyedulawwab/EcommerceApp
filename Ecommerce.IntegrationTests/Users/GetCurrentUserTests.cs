using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Ecommerce.API.Controllers.Auth;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Domain.Users;
using Ecommerce.Infrastructure;
using Ecommerce.Infrastructure.Auth;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Ecommerce.IntegrationTests.Users;

// These tests send real access token cookies, so they run the real JWT validation.
public sealed class GetCurrentUserTests
{
    private const string Email = "jane@example.com";
    private const string Password = "Password123!";
    private const string Url = "/api/v1/users/me";

    private readonly IntegrationTestFactory _factory;

    public GetCurrentUserTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetCurrentUser_ShouldReturnTheSignedInUser_WhenTheCookieIsValid(bool isAdmin)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        User user = await AddUserAsync(isAdmin);
        using HttpClient client = _factory.CreateClientWithCookies(accessToken: await LoginAsync());

        // Act
        HttpResponseMessage response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

        Assert.Equal(
            ["email", "firstName", "id", "isAdmin", "lastName"],
            body.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(user.Id.Value, body.GetProperty("id").GetGuid());
        Assert.Equal("Test", body.GetProperty("firstName").GetString());
        Assert.Equal("Customer", body.GetProperty("lastName").GetString());
        Assert.Equal(Email, body.GetProperty("email").GetString());
        Assert.Equal(isAdmin, body.GetProperty("isAdmin").GetBoolean());
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task GetCurrentUser_ShouldReturnTheStoredAdminFlag_WhenItChangedAfterLogin(bool isAdminAtLogin, bool isAdminNow)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        User signedInUser = await AddUserAsync(isAdminAtLogin);
        using HttpClient client = _factory.CreateClientWithCookies(accessToken: await LoginAsync());

        // The token still carries the role from login.
        await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<User>()
                .Where(user => user.Id == signedInUser.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.IsAdmin, isAdminNow)));

        // Act
        HttpResponseMessage response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

        Assert.Equal(isAdminNow, body.GetProperty("isAdmin").GetBoolean());
    }

    [Fact]
    public async Task GetCurrentUser_ShouldReturnUnauthorized_WhenThereIsNoCookie()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        // Assert
        await AssertUnauthorizedAsync(response, "Request.Unauthenticated");
    }

    [Fact]
    public async Task GetCurrentUser_ShouldReturnUnauthorized_WhenTheTokenHasExpired()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        User user = await AddUserAsync(isAdmin: false);
        using HttpClient client = _factory.CreateClientWithCookies(accessToken: CreateExpiredToken(user.Id));

        // Act
        HttpResponseMessage response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        // Assert
        await AssertUnauthorizedAsync(response, "Request.Unauthenticated");
    }

    [Fact]
    public async Task GetCurrentUser_ShouldReturnUnauthorized_WhenTheTokenIsChanged()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        await AddUserAsync(isAdmin: false);

        string[] parts = (await LoginAsync()).Split('.');
        char[] signature = parts[2].ToCharArray();
        Array.Reverse(signature);

        using HttpClient client = _factory.CreateClientWithCookies(accessToken: $"{parts[0]}.{parts[1]}.{new string(signature)}");

        // Act
        HttpResponseMessage response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        // Assert
        await AssertUnauthorizedAsync(response, "Request.Unauthenticated");
    }

    [Fact]
    public async Task GetCurrentUser_ShouldReturnUnauthorized_WhenTheUserNoLongerExists()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        User signedInUser = await AddUserAsync(isAdmin: false);
        using HttpClient client = _factory.CreateClientWithCookies(accessToken: await LoginAsync());

        await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<User>()
                .Where(user => user.Id == signedInUser.Id)
                .ExecuteDeleteAsync());

        // Act
        HttpResponseMessage response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        // Assert
        await AssertUnauthorizedAsync(response, UserErrors.NoLongerExists.Name);
    }

    private static async Task AssertUnauthorizedAsync(HttpResponseMessage response, string expectedCode)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal(expectedCode, problem.Extensions["code"]?.ToString());
    }

    // Signed with the app's own key, issuer and audience, so only its lifetime is wrong.
    private string CreateExpiredToken(UserId userId)
    {
        JwtOptions options = _factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        DateTime now = DateTime.UtcNow;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            Subject = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString())]),
            IssuedAt = now.AddHours(-2),
            NotBefore = now.AddHours(-2),
            Expires = now.AddHours(-1),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SecretKey)), SecurityAlgorithms.HmacSha256)
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private async Task<string> LoginAsync()
    {
        HttpResponseMessage response = await _factory.Client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginUserRequest(Email, Password), cancellationToken: TestContext.Current.CancellationToken);

        return SetCookies.GetValue(response, AuthCookieNames.AccessToken);
    }

    // Another user is saved first, so a query that ignores the signed-in user's id returns the wrong one.
    private Task<User> AddUserAsync(bool isAdmin)
    {
        return _factory.ExecuteScopeAsync(async sp =>
        {
            IAuthService authService = sp.GetRequiredService<IAuthService>();
            User user = UserData.Create(Email, authService.HashPassword(Password), isAdmin);

            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(UserData.Create("other@example.com", isAdmin: !isAdmin));
            await db.SaveChangesAsync();

            db.Add(user);
            await db.SaveChangesAsync();

            return user;
        });
    }
}
