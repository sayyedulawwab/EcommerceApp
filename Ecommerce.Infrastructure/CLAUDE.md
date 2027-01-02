# Ecommerce.Infrastructure — Conventions

Implements the Application ports, including `IApplicationDbContext`. Persistence is **EF Core + Npgsql (PostgreSQL)** with snake_case naming, plus Dapper query repositories for hand-written SQL.

## Folder layout

```
ApplicationDbContext.cs     DbContext + IApplicationDbContext + domain-event dispatch
Auth/                       AuthService (bcrypt), PasswordHashingOptions, JwtService, JwtOptions, JwtOptionsSetup, JwtOptionsValidator, JwtBearerOptionsSetup
Configurations/             {Entity}Configuration : IEntityTypeConfiguration<{Entity}>
Data/                       DataSeeder (users and coupons, Bogus), SampleCatalogSeeder, SampleCatalog, SampleDataOptions (+ Setup), SampleCatalog/ (catalog.json, pictures, SOURCES.md)
DomainEvents/               IDomainEventsDispatcher, DomainEventsDispatcher
Emails/                     EmailService (stub, no-op)
Health/                     DatabaseHealthCheck, RedisHealthCheck (behind GET /health)
Migrations/                 EF generated code: never hand-edit
Payments/                   SslCommerzPaymentGateway, SslCommerzOptions (+ Setup, Validator), OnlinePaymentOptionsSetup, UnfinishedPaymentsJob
Repositories/               Dapper query repositories ({Entity}QueryRepository)
Shop/                       ShopOptionsSetup (the options and their validator are in Application)
Storage/                    AzureBlobFileStorage, S3FileStorage, UnavailableFileStorage, StorageStartup, StorageOptions (+ Setup, Validator)
DependencyInjection.cs      AddInfrastructure(services, configuration)
```

---

## ApplicationDbContext

```csharp
public sealed class ApplicationDbContext(DbContextOptions options, IDomainEventsDispatcher domainEventsDispatcher)
    : DbContext(options), IApplicationDbContext
```

- One `DbSet<T>` property per aggregate root, declared on `IApplicationDbContext` and implemented as `public DbSet<Product> Products => Set<Product>();`. Child entities (`OrderItem`) have no set; they load through their root.
- `OnModelCreating` → `ApplyConfigurationsFromAssembly(...)`, so a new `IEntityTypeConfiguration<T>` is picked up automatically.
- `SaveChangesAsync`:
  1. `base.SaveChangesAsync` (commits).
  2. Collects domain events from every tracked `IHasDomainEvents` with `PullDomainEvents()` (which empties each list), and calls `IDomainEventsDispatcher.DispatchAsync`.
  3. Rethrows `DbUpdateConcurrencyException` as `Application.Exceptions.ConcurrencyException`, which the API returns as 409.
- `Product`, `Order`, `Coupon` and `Payment` have a concurrency token: a shadow `uint Version` mapped to PostgreSQL's `xmin` system column with `IsRowVersion()`. Two orders that read the same stock or the last coupon use can't both save, and two cancels of the same order can't both give the stock back. Npgsql doesn't create a column for `xmin`, so its migration only adds a history row. The token changes with any update of the row, so editing a product reads the stock again after a lost save: changed stock is `Product.StockChanged`, anything else stays `Concurrency.Conflict`. `ShopContent` has the same token as a property, `Version`, because clients get it and send it back: both an old version and a lost save are `Content.Changed`.
- **Dispatch is synchronous and in-request, after commit, with no outbox.** `DomainEventsDispatcher` creates a new DI scope per event and resolves every `IDomainEventHandler<TEvent>`. A handler exception surfaces to the HTTP request (→ 500) even though the data is already saved. Keep handlers idempotent and resilient. Inside an explicit transaction (`SampleCatalogSeeder`) dispatch runs before the commit.

---

## Entity configurations

```csharp
internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");

        builder.HasKey(product => product.Id);

        builder.Property(product => product.Id)
               .HasConversion(productId => productId.Value, value => new ProductId(value));

        builder.Property(product => product.Name)
               .HasMaxLength(200)
               .HasConversion(name => name.Value, value => ProductName.Create(value).Value);

        // Both columns are optional, so EF Core leaves Prices null for a row that has neither.
        builder.OwnsOne(product => product.Prices, pricesBuilder =>
        {
            pricesBuilder.Property(prices => prices.Bdt)
                         .HasColumnName("price_bdt")
                         .HasColumnType("decimal(18, 2)");

            pricesBuilder.Property(prices => prices.Usd)
                         .HasColumnName("price_usd")
                         .HasColumnType("decimal(18, 2)");
        });

        // The single price the previous release reads. Plain nullable properties, so a row loads
        // whichever of the two columns is null.
        builder.Property(product => product.PriceAmount)
               .HasColumnType("decimal(18, 2)");

        builder.Property(product => product.PriceCurrency)
               .HasConversion(currency => currency!.Code, code => Currency.FromCode(code).Value)
               .HasDefaultValue(Currency.Bdt);

        builder.Property(product => product.CreatedOnUtc);
        builder.Property(product => product.UpdatedOnUtc);

        builder.HasOne<Category>()
               .WithMany()
               .HasForeignKey(product => product.CategoryId);
    }
}
```

Rules:

- `internal sealed class {Entity}Configuration : IEntityTypeConfiguration<{Entity}>`, one per entity, in `Configurations/`.
- `ToTable("{snake_case_plural}")` explicitly. Columns get snake_case automatically from `UseSnakeCaseNamingConvention()`.
- **Every strongly typed ID** (key and FK) uses `HasConversion(id => id.Value, value => new XId(value))`.
- **Single-value VOs** convert back through their factory: `HasConversion(vo => vo.Value, value => ProductName.Create(value).Value)`. An invalid value in the database is a bug, so `.Value` throwing there is intended.
- **`Money`** uses `OwnsOne` with `decimal(18, 2)` amount and currency stored as its code via `Currency.FromCode(code).Value`, default `Currency.Bdt`. The resulting columns are `{prop}_amount` and `{prop}_currency`.
- **`ProductPrices`** uses `OwnsOne` with explicit column names (`price_bdt`, `price_usd`). EF Core logs a warning at startup that the owned type has no required column; that is intended, and code reads `product.Prices` as nullable. `products.price_amount` and `price_currency` are still written (`ProductPrices.PreferredPrice()`), but nothing here reads them for prices: responses and the search use the new columns. The search's price filter and sort use the chosen market's column, from a fixed mapping in `ProductQueryRepository`.
- Max lengths: names/codes/emails `200`, descriptions `2000`.
- **`products.specifications`** is one `jsonb` column (`[{"name": "...", "value": "..."}]`, default `'[]'`), mapped with a value converter and a value comparer, not EF Core's JSON mapping. The comparer compares the items, so a change inside the list is saved. It has a GIN index (`jsonb_path_ops`), which serves containment (`@>`) searches only.
- **`product_images`** cascades with its product, has a unique index on `(product_id, position)` and a check that the position is 1 to 5. Deleting a product reads the storage keys before the rows go.
- **`shop_content`** holds one row: its key is fixed (`ShopContentId.Only`) and a check refuses any other. Its migration adds the row. The price tags of the opening picture are one `jsonb` column, `opening_tags`. Neither it nor the two picture ids has a foreign key: a tagged product may be deleted, and a save removes the `shop_images` rows it stops using in the same `SaveChanges`, where a key would fail a lost save on the delete instead of on the version.
- `order_items.product_id`, `orders.coupon_id` and `products.category_id` are `Restrict`, not cascade: deleting a product, coupon or category must not delete order history or products. The delete handlers check first and return 409 (`HasOrders`, `HasProducts`); if a row is added between the check and the save, they catch the `DbUpdateException`, check again and return the same 409. `DeleteProduct` returns `ProductErrors.HasOrders` (409) first. `payments.order_id` is `Restrict` too: a record of money is never deleted with something else.
- **Cross-aggregate FKs** use `HasOne<OtherAggregate>().WithMany().HasForeignKey(x => x.OtherId)`, with no navigation property. Use a real navigation only where the domain has one (`OrderItem.Product`, `Order.OrderItems`).
- List each persisted property explicitly (`builder.Property(x => x.CreatedOnUtc);`), even when it needs no extra config, for readability.

---

## Query repositories (Dapper)

```csharp
internal sealed class ProductQueryRepository(NpgsqlDataSource dataSource) : IProductQueryRepository
{
    public async Task<IReadOnlyList<ProductResponse>> SearchAsync(SearchProductQuery query, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken);   // pooled; disposing returns it to the pool

        // ... build the SQL, then
        CommandDefinition command = new(sql, new { query.CategoryId, Page = page, PageSize = pageSize }, cancellationToken: cancellationToken);

        IEnumerable<ProductResponse> products = await connection.QueryAsync<ProductResponse>(command);

        return products.ToList();
    }
}
```

- Only for SQL that is better written by hand (see the Application guide). There are no generic or CRUD repositories: handlers use `IApplicationDbContext`.
- `NpgsqlDataSource` is internal to Infrastructure; Application never sees a connection.
- Write SQL against **snake_case** tables/columns and alias each column **`AS PascalCase`** to match the response property.
- **Always parameterize values** (`@Param` plus an anonymous object, or `DynamicParameters` when their number varies). Never interpolate user input. Dynamic `ORDER BY` columns come **only from a whitelist array**; direction is normalized to `ASC`/`DESC`.
- Get the paged total from a **separate `SELECT COUNT(*)`** sent with the page query in the same command (`QueryMultipleAsync`, one round trip), and return both as a `ProductSearchResult`. Build the `WHERE` clause once and use it in both statements so the total always matches the filters. A `COUNT(*) OVER ()` column was measured and is slower when there is no keyword (it sorts every matching row), but it was somewhat faster than the two statements when a keyword filtered the rows (the filter runs once instead of twice).
- Every `ORDER BY` ends with the primary key (`p.id`), so rows with equal sort values keep one order and offset pages never repeat or skip a row.
- A user keyword used with `ILIKE` goes through `EscapeLikePattern` (escapes `\`, `%`, `_`) and the SQL says `ESCAPE '\'`, so it matches as plain text. `products.name` has a trigram GIN index (`pg_trgm`, enabled with `HasPostgresExtension` in `OnModelCreating`) so the `'%...%'` search can use an index.
- A specification filter is a containment test, `specifications @> @SpecN::jsonb`, so the GIN index can serve it. The parameter is built with `ProductConfiguration.ToJson`, so it has the stored shape. Values of one name are joined with `OR`, names with `AND`. Names and values are compared exactly, case included.
- The category filters (`GetFiltersAsync`) group the specifications of a category's products in SQL. Equal counts are ordered with `COLLATE "C"`, so every server gives the same order.
- Pass the `cancellationToken` through `CommandDefinition`.
- Register each one in `AddPersistence`: `services.AddScoped<IXQueryRepository, XQueryRepository>();`.

---

## Migrations

- Create with: `dotnet ef migrations add <Name> --project Ecommerce.Infrastructure --startup-project Ecommerce.API`.
- `Migrations/**` is marked `generated_code` in `.editorconfig`. **Never hand-edit it.** Change the configuration and generate a new migration.
- Existing migrations: `Initial`, `UpdateDateTimeFields`, `MakeOrderUpdatedOnUtcNullable`, `AddProductConcurrencyToken`, `AddCouponsAndOrderCancellation` (backfills `order_items.unit_price_*` from the product's price at migration time), `RestrictCategoryDelete`, `AddCategoryUniqueIndexes`, `AddProductNameTrigramIndex` (enables `pg_trgm`, adds `ix_products_name`), `AddUserEmailUniqueIndex`, `AddRefreshTokens`, `NormalizeUserEmailCase` (lowercases existing `users.email`; fails if two rows differ only in case), `AddProductMarketPrices` (adds `products.price_bdt` / `price_usd`, copies `price_amount` into one of them by `price_currency`, makes the old two columns nullable), `AddProductSpecifications` (adds `products.specifications` and `ix_products_specifications`), `AddProductImages` (adds the `product_images` table), `AddOrderCheckoutDetails` (adds `orders.market`, `payment_method`, `delivery_fee` and the address columns, each nullable or with a default; fills `market` from the order's currency), `AddOrderClientOrderId` (adds the nullable `orders.client_order_id` with a unique index on user id and client order id, which replaces the index on user id), `AddOrderDeliverySteps` (adds the nullable `orders.paid_on_utc`, `packed_on_utc`, `shipped_on_utc` and `delivered_on_utc`; fails if an order has one of the removed statuses 2 and 3), `AddPayments` (adds the `payments` table, records the cash of cash orders already delivered and sets their `orders.paid_on_utc`), `AddShopContent` (adds the `shop_content` table and its one row), `AddOpeningPicture` (adds the `shop_images` table and `shop_content.opening_image_id`, `opening_phone_image_id` and `opening_tags`, nullable or with a default), `AddPaymentLastAskedOnUtc` (adds the nullable `payments.last_asked_on_utc`).
- The only acceptable hand edit is adding a data fix-up or a row the app can't run without (`migrationBuilder.Sql(...)`, with the SQL written in the migration itself, never taken from code that can change later) to a **new** migration you just generated, e.g. resetting values that the old schema forced (see `MakeOrderUpdatedOnUtcNullable`). Never edit a migration that has already been applied anywhere.
- Before committing, check that the generated `Up`/`Down` contains only the change you intended; anything else means the model drifted.
- In every other environment migrations are applied by the migration bundle (`deploy/migrations.Dockerfile`, run by `deploy/deploy.sh` before the containers switch), never at startup.
- Migrations are applied at startup **in Development only**, by `app.PrepareDevelopmentDatabaseAsync()` (extension in `Ecommerce.API/Extensions/DevelopmentDatabaseExtensions.cs`). It runs `MigrateAsync()`, then `DataSeeder.SeedData` only if `users` is empty, so a restart keeps the data and doesn't insert the fixed accounts twice. Products come from `SampleCatalogSeeder` (see Seeding).

---

## Dependency injection (`AddInfrastructure`)

| Service                                           | Lifetime   | Notes                                                    |
| ------------------------------------------------- | ---------- | -------------------------------------------------------- |
| `TimeProvider` → `TimeProvider.System`          | Singleton  | .NET's system clock                                      |
| `IEmailService` → `EmailService`                  | Transient  | Stub, returns `Task.CompletedTask`                        |
| `IDomainEventsDispatcher` → `DomainEventsDispatcher` | Transient |                                                         |
| `IDistributedCache` (Redis)                       | –          | `ConnectionStrings:Redis`; the L2 cache of `HybridCache`  |
| `HybridCache`                                     | Singleton  | `AddHybridCache`: 5 minutes in Redis, 1 minute in memory  |
| `ApplicationDbContext`                            | Scoped     | `UseNpgsql(...).UseSnakeCaseNamingConvention()`, `ConnectionStrings:Database` |
| `IApplicationDbContext` → same `ApplicationDbContext` | Scoped | `sp.GetRequiredService<ApplicationDbContext>()`           |
| `I{Entity}QueryRepository` → `{Entity}QueryRepository` | Scoped | Registered explicitly, one line each                     |
| `NpgsqlDataSource`                       | Singleton  | Owns the pool; `OpenConnectionAsync` for Dapper           |
| `IJwtService`, `IAuthService`                     | Singleton  |                                                          |
| `IFileStorage`                                    | Singleton  | `AzureBlobFileStorage`, `S3FileStorage` or `UnavailableFileStorage`, by `Storage:Provider` |
| `BlobContainerClient`                             | Singleton  | `Storage:Azure:*`; resolved only when the provider is `Azure` |
| `IAmazonS3`                                       | Singleton  | `Storage:S3:*`; resolved only when the provider is `S3`  |
| `IPaymentGateway`                                 | Transient  | `SslCommerzPaymentGateway`, a typed `HttpClient` |

---

## Payment gateway

- SSLCommerz, **sandbox only**: with `SslCommerz:StoreId` and `StorePassword` set, the app refuses to start unless the gateway's address is exactly `https://sandbox.sslcommerz.com` and `Payments:ShopUrl` is set. Without them `IsAvailable` is false and no market offers `Online`.
- The store password goes in the request body or, for some calls of the gateway, in the address. So the client has no factory loggers, follows no redirect, and the gateway class logs neither addresses, exception messages nor anything the gateway answered. A test checks the logs and the HTTP client's activities.
- The customer sent to the gateway is made up. Never send the order's name, address, phone or email.
- `UnfinishedPaymentsJob` is a hosted service with a one-minute timer that does nothing when no gateway is set up. Each round sends the same `RecordPaymentCommand` as the gateway's return and notice, once per payment that is due or whose order waits to expire, and then `ExpireOrderCommand` for each order nobody paid in time, if the gateway answered about all its pending payments. Each has a scope of its own, and every error is caught and logged: one that leaves a `BackgroundService` stops the whole app. Two instances may run it at once; the concurrency tokens keep the results right.

---

## File storage

- Handlers take `IFileStorage`. A missing key on read is `FileStorageErrors.NotFound`; storage that can't be reached is `FileStorageErrors.Unavailable` (503). A cancelled call throws, and so does any other refusal (a wrong key, or a missing container or bucket on save and read): that is a setup mistake. Deleting succeeds when there is nothing to delete, also when the container or bucket is missing. On AWS, a key that may not list the bucket gets 403 for a missing file, so reading it throws instead of answering not found.
- `Storage:Provider` is `Azure`, `S3` or empty. Empty: the app starts, logs one warning, and every call answers unavailable. An unknown value, `Azure` without `Storage:Azure:ConnectionString` and `Storage:Azure:Container`, or `S3` without `Storage:S3:Bucket`, `Region`, `AccessKeyId` and `SecretAccessKey`, stops the start (`StorageOptionsValidator`). `Storage:S3:ServiceUrl` is only for an emulator.
- Both clients try twice, each try limited to 3 s. For S3 that ends when the answer starts: reading the content has no limit of its own, and stops when the caller leaves. Saving has its own limit of 30 s for the whole call, retry included, because sending a 5 MB file in 3 s would need 1.7 MB/s to the storage.
- `StorageStartup` creates the container, or the bucket of an emulator (`ServiceUrl` set), **in Development only**. Elsewhere they are created with the account.
- There is no health check for storage: `/health` stays `Healthy` while it is down.
- A new provider implements `IFileStorage` and gets a subclass of `FileStorageContractTests` in the integration tests.

---

## Options pattern

Bind configuration with an `IConfigureOptions<T>` setup class, registered via `services.ConfigureOptions<TSetup>()`:

```csharp
internal sealed class JwtOptionsSetup(IConfiguration configuration) : IConfigureOptions<JwtOptions>
{
    private const string SectionName = "Jwt";

    public void Configure(JwtOptions options)
    {
        configuration.GetSection(SectionName).Bind(options);
    }
}
```

Consumers take `IOptions<T>`. Follow this pattern for new settings.

---

## Auth

- `JwtService`: issues the access token with `JsonWebTokenHandler` (not `JwtSecurityTokenHandler`): HS256, claims `ClaimTypes.Email` + `ClaimTypes.NameIdentifier` (user id) + `ClaimTypes.Role` for admins, 15-minute expiry (`Jwt:AccessTokenLifetimeMinutes`). It also makes refresh tokens: 32 bytes from `RandomNumberGenerator`, Base64Url, and hashes them with SHA-256 (hex) for storage.
- `JwtBearerOptionsSetup` (`IConfigureNamedOptions<JwtBearerOptions>`) validates issuer, audience, lifetime (30 s clock skew), signing key and the algorithm (HS256 only). Validation runs through `JsonWebTokenHandler`: `UseSecurityTokenValidators` stays `false`. The claims keep the `ClaimTypes.*` names `JwtService` wrote, so `ClaimTypes.NameIdentifier` resolves in controllers whatever `MapInboundClaims` is.
- `JwtOptionsValidator` (`IValidateOptions<JwtOptions>`, run by `ValidateOnStart`): the host fails to start when `Jwt:SecretKey` is missing or shorter than 32 bytes. There is **no signing key in any committed file**: set it with `dotnet user-secrets` (`UserSecretsId` is on the API project) or the `Jwt__SecretKey` environment variable.
- `AuthService`: **bcrypt** through `BCrypt.Net-Next`, work factor 12 by default (`PasswordHashing:WorkFactor`, accepted range 10 to 16). The salt is inside the hash, so `users` has no salt column. No pre-hashing: bcrypt only uses the first 72 bytes of a password, so the register validator rejects longer ones (72 UTF-8 bytes) and login never matches them.
- `VerifyPassword` returns `false` for a stored value that is not a bcrypt hash (no exception). `NeedsRehash` is true when the stored work factor differs from the configured one; login then saves a new hash. `VerifyAgainstDummyHash` does the same work for an unknown email, so login takes about as long whether or not the email exists.
- `RefreshToken` rows (table `refresh_tokens`, unique index on `token_hash`) are revoked with `ExecuteUpdateAsync` and a `RevokedOnUtc IS NULL` condition, so only one of two concurrent refreshes with the same token wins.
- `UniqueConstraintException` (a `DbUpdateException`): `ApplicationDbContext.SaveChangesAsync` throws it for PostgreSQL error 23505, with the constraint name. Handlers that already catch `DbUpdateException` keep working; the register handler catches this one to return 409.

---

## Caching

- `AddHybridCache` registers `HybridCache` with default entry options of 5 minutes in Redis (`Expiration`) and 1 minute in memory (`LocalCacheExpiration`). These are unmeasured starting values. The L2 cache is the Redis `IDistributedCache` registered next to it.
- Values are serialized with `System.Text.Json` (the `HybridCache` default), so cached responses need public `init`/`set` properties. There is no custom cache wrapper or key registry.
- Tag invalidation (`RemoveByTagAsync`) is logical: it records "ignore entries created before now" for the tag in Redis and in the calling instance's memory. Other instances' in-memory copies are not touched and live until `LocalCacheExpiration`.
- The integration test factory clears Redis and also calls `RemoveByTagAsync("*")` between tests, because flushing Redis alone leaves the in-memory copies.


---

## Seeding

Everything goes through the domain factories.

- **`DataSeeder`** (Development only, when `users` is empty): 10 users from Bogus and the two fixed accounts (all with password `test1234`), and the coupons.
- **`SampleCatalogSeeder`** (a hosted service, any environment): with `SampleData:SeedCatalog` `true` and `products` empty, saves the 12 categories and 48 products of `Data/SampleCatalog/catalog.json`. A category with the same name, or else the same code (both are unique), is reused. It adds no users. `appsettings.Development.json` turns it on.
  - One transaction holds `pg_try_advisory_xact_lock`, so of two instances starting at once one seeds and the other starts without waiting. A failure leaves no rows and is logged; the next start tries again. A catalog file that isn't valid stops the start (`InvalidDataException`).
  - It also gives the shop the opening picture of `catalog.json` (`openingPicture`: a wide and a phone picture, and price tags by product name), after the products' pictures and in the same transaction. A shop that already has one keeps it, and storage that doesn't take the pictures leaves it without.
  - Pictures are saved through `IFileStorage` before the rows commit. Storage that is off, unavailable or too slow (20 s for all pictures) ends the pictures there: the products are saved, and the rest have none. A wrong key or a missing container or bucket throws instead, so nothing is seeded until it is fixed. Files can stay unused in storage when the commit fails.
  - Registered after `StorageStartup`, which creates the container in Development.
- The pictures are copied to the output and publish folders (`Ecommerce.Infrastructure.csproj`), so to the API's image. A new picture needs a line in `SOURCES.md` (`SampleCatalogTests`).
