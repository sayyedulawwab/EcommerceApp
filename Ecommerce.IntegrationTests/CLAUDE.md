# Ecommerce.IntegrationTests — Conventions

End-to-end tests over **real HTTP** against the full API host (`WebApplicationFactory<Program>`) and **real PostgreSQL, Redis, Azurite and Floci** containers (Testcontainers; Floci is an S3 emulator). The database is reset between tests with Respawn.

- xUnit (`Xunit` is a global using), default **`Assert.*` only**. There is no mocking library; real implementations are used except for the overrides below.
- **Docker must be running.** Run: `dotnet test Ecommerce.IntegrationTests/Ecommerce.IntegrationTests.csproj`.
- One `IntegrationTestFactory` is shared by the whole run (`[assembly: AssemblyFixture]` in `Infrastructure/AssemblySetup.cs`): one PostgreSQL container, one Redis container, one Azurite container, one Floci container and one API host. The tests share that state, so they run one at a time (`CollectionBehavior.CollectionPerAssembly`).

## Layout

```
Infrastructure/
  AssemblySetup.cs                Registers the factory as the assembly fixture and turns off parallel test classes
  IntegrationTestFactory.cs       WebApplicationFactory<Program> + IAsyncLifetime (the fixture every test uses)
  DatabaseReset.cs                Respawn wrapper (Postgres adapter, ignores __EFMigrationsHistory)
  FakeEmailService.cs             Records sent emails (SentEmail: To, Subject, Body)
  TestAuthenticationHandler.cs    "Test" scheme: user id from X-Test-User-Id (else a fixed id), admin role from its role header
  HookedFileStorage.cs            The real file storage with a hook after each save, a replaceable save result and deletes that can fail
  FailingSaves.cs                 EF interceptor: a save that fails before or after its commit, and a database that stays away
  HookedSaves.cs                  EF interceptor: sends another request once, just before the first save
  RacingSaves.cs                  EF interceptors that make one request lose a race: hooks before a save, as it fails and before a read
  CountingReads.cs                EF interceptor: counts the queries, to show a page doesn't take one per row
  AdjustableClock.cs              The app's TimeProvider for a test that moves the time forward; raw SQL's now() stays at the real time
Helpers/
  {Entity}Data.cs                 Static builders with defaults: CategoryData, UserData, ProductData, CouponData, OrderData
  ImageData.cs, ProductImageSetup.cs   Picture files and uploads; a product to add them to, its rows and stored files
  PlacedOrder.cs, AdminOrderData.cs    An order placed through the API (CreateAsync resets the database first); an admin's steps on it
  ShopImageSetup.cs               Uploads of the shop's own pictures, their rows and files
{Module}/
  {Action}Tests.cs                One class per endpoint/action, e.g. Products/AddProductTests.cs, Orders/PlaceOrderTests.cs
Payments/
  FakeSslCommerz.cs               An HTTPS server on this machine that answers as the gateway's sandbox; the real gateway class talks to it
  PaymentHost.cs                  A host with online payment set up against it, the calls a customer and the gateway make, a clock to move (Clock) and the job's rounds (RunJobAsync)
  ActivityRecorder.cs             Keeps what a trace could hold, to show the store password is in none
Migrations/
  {Migration}Tests.cs             A migration that changes existing data or fills a new column by default, run from the migration before it; or one that adds a row, run on a new database
SampleData/
  SampleCatalog{,Seeding}Tests.cs  The shipped catalog and pictures as a whole, and seeding them at startup
Storage/
  FileStorageContractTests.cs     What every IFileStorage must do; AzureFileStorageTests runs it against Azurite, S3FileStorageTests against Floci
  StorageStartupTests.cs          Wrong or missing settings
  {,S3}StorageUnavailableTests.cs Storage that is down or refuses
```

## What `IntegrationTestFactory` sets up

- A `postgres:18.6` container. `ConnectionStrings:Database` is overridden to point at it, and `ApplicationDbContext` and `NpgsqlDataSource` are re-registered against it.
- A `redis:8.10.3` container (the image `infra.compose.yml` runs). `ConnectionStrings:Redis` points at it, so caching runs against real Redis. `ResetDatabaseAsync()` flushes it along with the database, so a cached result from an earlier test can't hide newly seeded rows. Respawn also empties `shop_content`, so the factory reads the row once, right after migrating, and the reset adds it again. The factory turns off HybridCache's in-memory layer (`HybridCacheEntryFlags.DisableLocalCache`), so Redis is the only cache and the flush clears everything. `IEmailService` is replaced by `FakeEmailService` (`_factory.Emails`), which records each email so tests can assert what a domain event handler sent. `ResetDatabaseAsync()` clears it. Seeding a user raises its welcome email, so call `_factory.Emails.Clear()` after seeding when a test checks a later email.
- `UnfinishedPaymentsJob` is removed, so no timer changes payments while a test looks at them.
- An Azurite container (the image `infra.compose.yml` runs), with `Storage:Provider` `Azure` pointing at it. `ResetDatabaseAsync()` doesn't empty it, so each storage test uses its own key.
- A Floci container (pinned by version and digest). The factory's host doesn't use it: a test that wants S3 builds its own host from `S3StorageSettings()`. Floci accepts any key, so a refused key is tested against a fake server.
- Authentication keeps the real JwtBearer scheme and adds the `Test` scheme behind a policy scheme (`TestOrBearer`). A request with `Authorization: Test` goes to `TestAuthenticationHandler`; anything else goes to JwtBearer, which reads the token only from the `__Host-access_token` cookie, so 401s and token validation are real.
- Clients use `https://localhost` (the auth cookies are `Secure`) and send `X-CSRF: 1` (`ConfigureClient`), as the browser frontend must. `CsrfHeaderTests` removes the header.
- In the `Test` scheme, `ClaimTypes.NameIdentifier` is the `X-Test-User-Id` header value if present, otherwise `TestAuthenticationHandler.UserId` (`11111111-1111-1111-1111-111111111111`, which doesn't exist in `users`).
- The environment is `Development`, so **host startup runs `PrepareDevelopmentDatabaseAsync()` (migrate + users and coupons, since the container starts empty)** against the container. The factory sets `SampleData:SeedCatalog` to `false`, so no products are seeded; `SampleData/SampleCatalogSeedingTests` turns it on for hosts of its own. The test calls `MigrateAsync()` again and then creates the Respawn checkpoint.
- Helpers: `Client` (`Test` scheme, the fixed user id, no cookie jar so one test's login cookies can't reach the next), `CreateClient()` (no `Authorization` header, so it goes to JwtBearer, with a cookie jar that keeps the cookies login sets, like a browser: use it for anonymous calls, 401s and signed-in flows), `CreateClientWithCookies(accessToken, refreshToken)` (sends exactly those cookies, for a tampered or already rotated token), `CreateClientWithoutCookieJar()`, `SetCookies.Find/GetValue` (read a response's `Set-Cookie`), `CreateClientForUser(Guid userId)` (authorized as a specific user; dispose it with `using`), `CreateAdminClient()` (an admin, for product, category, coupon and shop content writes), `ResetDatabaseAsync()`, `ExecuteScopeAsync(...)` / `ExecuteScopeAsync<TResult>(...)` for direct DbContext access, `CreateScope()`.

## Test structure

```csharp
public sealed class AddProductTests
{
    private readonly IntegrationTestFactory _factory;

    public AddProductTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AddProduct_ShouldCreateProduct_WhenRequestIsValid()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(category);
            await db.SaveChangesAsync();
        });

        AddProductRequest request = ProductData.Create(category.Id.Value);

        // Act
        using HttpClient adminClient = _factory.CreateAdminClient();

        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/api/v1/products", request, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Product? product = await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            ProductName productName = ProductName.Create(request.Name).Value;
            return await db.Set<Product>().FirstOrDefaultAsync(p => p.Name == productName);
        });

        Assert.NotNull(product);
        Assert.Equal(request.Name, product.Name.Value);
        Assert.Equal(category.Id, product.CategoryId);
    }
}
```

Rules:

- `public sealed class {Action}Tests`, with the assembly's factory injected through the constructor into a `private readonly` field. Don't add `IClassFixture<IntegrationTestFactory>`: it would start a second set of containers.
- Test names: **`{Action}_Should{Outcome}_When{Condition}`** (`AddProduct_ShouldReturnNotFound_WhenCategoryDoesNotExist`).
- **Start every test with `await _factory.ResetDatabaseAsync();`**. The dev seed data and other tests' data must not leak in.
- **AAA** comments in every test.
- **Seed through domain factories** via `Helpers/{Entity}Data` builders (optional parameters with defaults) and `ExecuteScopeAsync` + `ApplicationDbContext`. Never use raw SQL inserts. Raw SQL is only for rows the current model can't write: the migration test seeds the previous schema (`Migrations/`, in a separate database), `ProductData.Clear*Async` empties price columns, and `ProductData.InsertWithoutSpecificationsAsync` inserts as the previous release does.
- In `Helpers/`, `Create(...)` returns the API's `{Verb}{Entity}Request` where one exists (`ProductData.Create(categoryId)` → `AddProductRequest`). Domain-entity builders get an explicit name (`ProductData.CreateProduct(categoryId, priceAmount, currencyCode)`). `CategoryData.Create` / `UserData.Create` return entities because those resources have no request in these tests.
- **Endpoints that use the current user** (orders, reviews) need a real user because `orders.user_id` / `reviews.user_id` are FKs to `users`. Seed `UserData.Create()`, then call the API with `using HttpClient client = _factory.CreateClientForUser(user.Id.Value);`. `_factory.Client`'s fixed user is fine only for paths that fail before inserting (validation, 404).
- Don't use `!` on values that `Assert.NotNull` already proved non-null; the analyzer flags it (S8969) and the build fails.
- Call versioned routes (`/api/v1/{resource}`) with `PostAsJsonAsync` / `GetAsync` / `PutAsJsonAsync` / `DeleteAsync`.
- Assert the **HTTP status first**, then verify persisted state by querying `ApplicationDbContext` in a fresh scope. Compare value objects by constructing them (`ProductName.Create(...).Value`, `category.Id`).
- Cover the success path and each failure status the endpoint can return (400 validation, 401 credentials, 403 role, 404 lookup, 409 conflict). One 400 test per endpoint is enough: each validation rule is tested in `Ecommerce.Application.UnitTests`. Failures are `ProblemDetails`: read them with `ReadFromJsonAsync<ProblemDetails>()` and assert the `code` extension (`problem.Extensions["code"]?.ToString()`).
- A rule backed by a unique index gets a concurrency test: fire the same request several times with `Task.WhenAll` and assert one 2xx, the rest 409, and one row (`AddCategoryTests`, `AddCouponTests`).
- The in-memory test server doesn't enforce body size limits. Tests of those run a host on Kestrel (`UseKestrel(0)`, `StartServer()`), as `Products/UploadSizeLimitTests` does.
- `Auth/AccessTokenCookieTests` covers the real JWT path with the cookies `/api/v1/auth/login` sets: the cookie attributes, the user id claim reaching controllers, and that a valid token sent as a `Bearer` header is refused. `Auth/RefreshTokenTests` and `Users/GetCurrentUserTests` send real cookies too. Other tests use the `Test` scheme helpers.
- The factory supplies what the app needs to start: a random `Jwt:SecretKey` per run, `PasswordHashing:WorkFactor` 10 (the lowest accepted, to keep logins fast) and `RateLimiting:Credentials:PermitLimit`, `RateLimiting:Tokens:PermitLimit` and `RateLimiting:PaymentCallbacks:PermitLimit` 100000. Tests that need other settings (`JwtStartupTests`, `RateLimitTests`) call `_factory.WithWebHostBuilder(...)` and `ConfigureAppConfiguration` for a separate host on the same containers.
- `Auth/RefreshTokenTests` covers rotation, reuse detection (revokes all of the user's tokens), expired, unknown and missing tokens, cookies cleared on failure and logout, and logout.
