# Ecommerce.Application — Conventions

Use-case layer: commands, queries, handlers, validators, responses, and the ports (interfaces) that Infrastructure implements. It references **Domain only**, plus EF Core (for `DbSet<T>` and LINQ), FluentValidation, Scrutor, `Microsoft.Extensions.Options`, `Microsoft.Extensions.Logging.Abstractions` and `Microsoft.Extensions.Caching.Abstractions` (for `HybridCache`). It does not reference Dapper, Npgsql or Redis.

## Folder layout

```
Abstractions/
  Auth/        IAuthService (bcrypt hash/verify/rehash), IJwtService (access token, refresh token generation and hashing)
  Behaviors/   LoggingHandlers, ValidatingHandlers
  Data/        IApplicationDbContext (DbSets + SaveChangesAsync)
  Emails/      IEmailService
  Messaging/   ICommand, ICommand<T>, IQuery<T>, ICommandHandler<...>, IQueryHandler<...>
  Payments/    IPaymentGateway (whether online payment is set up, opening the gateway's payment page, asking about a payment)
  Storage/     IFileStorage (save, open for reading, delete), StoredFile, FileStorageErrors,
               ImageFiles (what every kind of picture does with its file: store, save the row, open, delete),
               ImageValidationRules (an uploaded picture)
Exceptions/    ConcurrencyException
{Module}/
  {Entity}Response.cs            shared response at module root
  ProductSpecificationItem.cs    input shared by add and edit, with its validator and list rules (Products)
  OrderResponseData.cs           loads and maps OrderResponse for every order read (Orders)
  OrderStatusRules.cs            the status filter rule of the two order lists (Orders)
  {Verb}{Entity}/                one folder per operation
    {Verb}{Entity}Command.cs | {Name}Query.cs
    {...}Handler.cs
    {...}Validator.cs            commands only
    {Feature}Response.cs         feature-specific response, if any
Shop/          ShopOptions (+ Validator), MarketPaymentMethods (which methods a market offers), GetShopSettings, GetShopContent, EditShopContent, AddShopImage, GetShopImage
Payments/      OnlinePaymentOptions (+ Validator), PaymentCallbackPaths (where the gateway comes back to), PaymentNoteRules (the note an admin closes a payment with), StartPayment, RecordPayment, GetUnfinishedPayments (the attempts to ask the gateway about now, and the orders nobody paid in time), MarkPaymentRefunded, AcceptPayment
DependencyInjection.cs           AddApplication()
```

Settings that a use case reads are an options class here, taken as `IOptions<T>` (`ShopOptions`). Infrastructure binds and registers it, with its validator.

---

## Messaging abstractions (no MediatR)

```csharp
public interface ICommand;
public interface ICommand<TResponse>;
public interface IQuery<TResponse>;

public interface ICommandHandler<in TCommand> where TCommand : ICommand
{ Task<Result> HandleAsync(TCommand command, CancellationToken cancellationToken); }

public interface ICommandHandler<in TCommand, TResponse> where TCommand : ICommand<TResponse>
{ Task<Result<TResponse>> Handle(TCommand command, CancellationToken cancellationToken); }

public interface IQueryHandler<in TQuery, TResponse> where TQuery : IQuery<TResponse>
{ Task<Result<TResponse>> Handle(TQuery query, CancellationToken cancellationToken); }
```

Controllers inject the closed handler interface directly (`ICommandHandler<AddProductCommand, Guid>`). There is no mediator or dispatcher.

### DI and decorators (`DependencyInjection.AddApplication`)

- Scrutor scans this assembly and registers **every** `IQueryHandler<,>`, `ICommandHandler<>`, `ICommandHandler<,>` and `IDomainEventHandler<>` implementation (including `internal` ones) as **scoped**. New handlers need no registration.
- Decorators are applied with `TryDecorate`. The resulting order is **`LoggingHandlers` → `ValidatingHandlers` → handler** for both commands and queries.
- `AddValidatorsFromAssembly` auto-registers all validators.
- **Query validators run too**: `ValidatingQueryHandler` wraps every `IQueryHandler`, exactly like the command one. A query with a `{Query}Validator` (`SearchProductQueryValidator`, `SearchOrdersQueryValidator`) gets a 400 `ValidationError` before its handler runs; a query without one is not affected. Handlers do not inject `IValidator`.
- A new cross-cutting concern is a new decorator class in `Abstractions/Behaviors/`, registered with `TryDecorate`. Only add one when asked; there are no MediatR-style pipeline behaviors.
- **Domain event handlers** (`internal sealed class XDomainEventHandler : IDomainEventHandler<XDomainEvent>`) live in Application and are picked up by the scan. Put each in the module folder next to the use case that triggers it (`Users/Register/SendWelcomeEmailDomainEventHandler.cs`, `Orders/PlaceOrder/SendOrderConfirmationDomainEventHandler.cs`). The event carries only IDs, so the handler loads what it needs with `AsNoTracking()` and returns quietly if the entity is gone.

---

## Commands & queries

**Positional records**, one per file, carrying **primitives only** (`Guid`, `string`, `decimal`, `int`, nullable for optional filters). Never use domain types. The exception is an upload: `AddProductImageCommand` and `AddShopImageCommand` carry the file as a `Stream`.

```csharp
public record AddProductCommand(string Name, string Description, decimal? PriceBdt, decimal? PriceUsd, int Quantity, Guid CategoryId, List<ProductSpecificationItem>? Specifications = null) : ICommand<Guid>;
public record EditCategoryCommand(Guid Id, string Name, string Code) : ICommand<Guid>;
public record DeleteCategoryCommand(Guid Id) : ICommand<Guid>;

public record GetCategoriesQuery() : IQuery<IReadOnlyList<CategoryResponse>>;
public record GetProductByIdQuery(Guid Id) : IQuery<ProductDetailResponse>;
public record SearchProductQuery(Guid? CategoryId, decimal? MinPrice, decimal? MaxPrice, string? Keyword,
    int Page, int PageSize, string? SortColumn, string? SortOrder, string? Market,
    List<string>? Spec = null) : IQuery<PagedList<ProductResponse>>;

// Nested line items: a small record in the same file
public record OrderStockItem(Guid ProductId, int Quantity);
public record PlaceOrderCommand(Guid UserId, string Market, List<OrderStockItem> Items, ...) : ICommand<PlacedOrderResponse>;
```

- **Write commands return `Guid`**: the affected entity's id (create, edit and delete alike). The exceptions are `DeleteProductImageCommand`, the steps of an order (cancel, expire, pack, ship, deliver) and closing a payment (`MarkPaymentRefundedCommand`, `AcceptPaymentCommand`), each an `ICommand` with no value (204), `StartPaymentCommand`, which returns the gateway's page, `RecordPaymentCommand`, which returns the id of the payment's order, if any, and whether the gateway answered, and `PlaceOrderCommand`, whose `PlacedOrderResponse` also says whether the order had been placed before.
- List queries return `IReadOnlyList<{Entity}Response>`. Single-item queries return `{Entity}Response`, or `{Entity}DetailResponse` when one item has more fields than the list (`ProductDetailResponse` adds `specifications`). Paged queries return `PagedList<{Entity}Response>`.
- The acting user is a command field (`Guid UserId`) supplied by the controller from JWT claims.
- Login is a command (`LoginUserCommand : ICommand<AuthTokensResponse>`) because it stores a refresh token (and may rehash the password). Queries stay read-only.

---

## Command handlers

```csharp
internal sealed class EditCategoryCommandHandler(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider)
    : ICommandHandler<EditCategoryCommand, Guid>
{
    public async Task<Result<Guid>> Handle(EditCategoryCommand request, CancellationToken cancellationToken)
    {
        Category? category = await dbContext.Categories.FirstOrDefaultAsync(category => category.Id == new CategoryId(request.Id), cancellationToken);

        if (category is null)
        {
            return Result.Failure<Guid>(CategoryErrors.NotFound);
        }

        category = Category.Update(
            category,
            new CategoryName(request.Name),
            new CategoryCode(request.Code),
            timeProvider.GetUtcNow().UtcDateTime);

        await dbContext.SaveChangesAsync(cancellationToken);

        return category.Id.Value;
    }
}
```

Rules:

- **`internal sealed class`** with a **primary constructor**. Dependencies are `IApplicationDbContext`, query repositories, `HybridCache`, and Application ports (`IAuthService`, ...), and .NET's `TimeProvider`. Never inject `ApplicationDbContext` or other Infrastructure types.
- The `HandleAsync` parameter is named `request`.
- **Ordering:**
  1. Load each referenced entity. If one is missing, `return Result.Failure<T>({Entity}Errors.NotFound);`.
  2. Run business checks such as duplicates. Failures return `{Entity}Errors.X` (e.g. `UserErrors.AlreadyExists` when `dbContext.Users.AnyAsync(...)` finds the email).
  3. Build value objects from primitives with their `Create` (`ProductName.Create(request.Name)`, `ProductPrices.Create(request.PriceBdt, request.PriceUsd)`, `Rating.Create(...)`). Build them before step 1 or 2 when a query needs them (`RegisterUserCommandHandler` checks for the email). If any fails, return `ValidationError.Collect(name, description, prices)` (400 with every failed value):
     ```csharp
     if (name.IsFailure || description.IsFailure || prices.IsFailure)
     {
         return Result.Failure<Guid>(ValidationError.Collect(name, description, prices));
     }
     ```
  4. Change state **only through the domain**: `X.Create(...)`, `X.Update(x, ...)`, `product.RemoveStock(...)`. Never set entity properties from a handler. Domain methods that return `Result` are propagated the same way:
     ```csharp
     Result removeStockResult = product.RemoveStock(quantity, timeProvider.GetUtcNow().UtcDateTime);

     if (removeStockResult.IsFailure)
     {
         return Result.Failure<Guid>(removeStockResult.Error);
     }
     ```
  5. Stage new or removed entities with `dbContext.{Set}.Add` / `Remove`. An entity loaded through the DbContext is tracked, so an edit needs no `Update` call.
  6. `await dbContext.SaveChangesAsync(cancellationToken);`. Exactly once, at the end, and **never on a failure path**.
  7. Clear the product cache if the write affects cached reads (see Caching).
  8. `return entity.Id.Value;` (implicit `Result<Guid>`).
- Timestamps always come from `timeProvider.GetUtcNow().UtcDateTime`.
- Pass `cancellationToken` through every async call.
- A file that belongs to a row is stored before the row. When saving the row fails, delete the file only after checking that the row isn't there: PostgreSQL can commit a row whose answer is lost (`AddProductImageCommandHandler`).
- Side effects such as email belong in a domain-event handler, not inline here.

---

## Validators

```csharp
public class AddProductCommandValidator : AbstractValidator<AddProductCommand>
{
    public AddProductCommandValidator()
    {
        RuleFor(c => c.Name).NotEmpty();
        RuleFor(c => c.Quantity).GreaterThanOrEqualTo(0);
        RuleFor(c => c.CategoryId).NotEmpty();
    }
}
```

- One `public class {Command}Validator : AbstractValidator<{Command}>` per command, in its feature folder, with a **parameterless** constructor.
- Lambda parameter `c` (or the entity's initial, e.g. `r` for reviews).
- Messages use FluentValidation defaults, or inline `.WithMessage("Please provide a comment.")` when a friendlier message helps. There is no message catalog.
- Validators check **shape** (required, ranges, lengths). Rules that need the database (existence, uniqueness) go in the handler and return a domain error.
- **Every command has a validator, and a query that takes user input gets one too** (`SearchProductQueryValidator`: sort column whitelist, page size at most 100).
- **Every command has a validator.** String fields get `.MaximumLength(...)` matching their column (names/codes/emails 200, descriptions 2000), prices get `.GreaterThan(0)` and `.PrecisionScale(...)` matching `decimal(18, 2)`, and stock quantities get `.GreaterThanOrEqualTo(0)`. The value objects check the same rules again, so the validator is for early, per-field feedback, not the only guard.
- New free text also refuses the NUL character (see `OrderAddressValidator`): PostgreSQL can't store it in text, so the save would fail with a 500. Older fields don't have this check yet.
- Collections: `RuleFor(c => c.Items).NotEmpty();` plus `RuleForEach(c => c.Items).NotNull().ChildRules(item => { item.RuleFor(i => i.Quantity).GreaterThan(0); });` (see `PlaceOrderCommandValidator`). `NotNull()` is needed: the JSON reader accepts `null` as a list item, and `ChildRules` skips it.
- A list that two commands take has its rules in one place: the specifications use `ValidSpecifications()` (the whole list) and `ProductSpecificationItemValidator` (each item) from `Products/`.
- **An error carries the name the client sent.** When a command's property is named differently from the request's (`ExpiresOnUtc` and `ExpiresOn`), end the rule with `.OverridePropertyName("ExpiresOn")`. A request that can't be bound already uses the request's name, so a client sees one name per field.
- On failure the decorator returns `ValidationError` (400). Its `Errors` contains `Error.BadRequest(PropertyName, ErrorMessage)` per failure, and the handler is never called.

---

## Query handlers & responses

### DbContext queries (default for get-by-id / get-all)

```csharp
internal sealed class GetCategoryByIdQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetCategoryByIdQuery, CategoryResponse>
{
    public async Task<Result<CategoryResponse>> Handle(GetCategoryByIdQuery request, CancellationToken cancellationToken)
    {
        Category? category = await dbContext.Categories
            .AsNoTracking()
            .FirstOrDefaultAsync(category => category.Id == new CategoryId(request.Id), cancellationToken);

        if (category is null)
        {
            return Result.Failure<CategoryResponse>(CategoryErrors.NotFound);
        }

        var categoryResponse = new CategoryResponse()
        {
            Id = category.Id.Value,
            Name = category.Name.Value,
            Code = category.Code.Value
        };

        return categoryResponse;
    }
}
```

- Use `AsNoTracking()` on reads that don't change anything, and `Include` for the children the response needs (`OrderResponseData`).
- Load many entities by ID in one query (`Where(p => ids.Contains(p.Id))`), never one query per item in a loop (`PlaceOrderCommandHandler`).

### Responses

```csharp
public sealed class ProductResponse
{
    public Guid Id { get; init; }
    public string Name { get; init; }
    public decimal? PriceBdt { get; init; }
    public decimal? PriceUsd { get; init; }
    public DateTime CreatedOnUtc { get; init; }
    public DateTime? UpdatedOnUtc { get; init; }
    public List<ReviewResponse> Reviews { get; init; } = [];
}
```

- `public sealed class` with `{ get; init; }` properties. The one exception is the tiny `sealed record AccessTokenResponse(string AccessToken)`.
- **Flatten value objects to primitives**: IDs as `Guid` (`x.Id.Value`), wrapped strings via `.Value`, `Money` as `{Prop}Amount` + `{Prop}Currency` (`UnitPrice.Currency.Code`), `ProductPrices` as `PriceBdt` + `PriceUsd` (both `null` when the product has no price), enums via `.ToString()`.
- Child collections are nested response lists initialized to `[]`.
- **Map inline in the handler** with object initializers and LINQ `Select`. Never return domain entities, and don't add mapper classes or AutoMapper. When several queries return the same response, its loading and mapping move together to a static class at the module root (`OrderResponseData`).

### Query repositories (hand-written SQL with Dapper)

Commands and simple reads use `IApplicationDbContext`. A read goes behind a **query repository** when the SQL is better written by hand: joins over several tables that return selected columns, search with dynamic filters and paging, stored procedures, or operations that are easier or faster in raw SQL. The interface lives in Application (`Products/IProductQueryRepository.cs`), the Dapper implementation in Infrastructure (`Repositories/ProductQueryRepository.cs`). The handler keeps the defaults, caching and paging:

```csharp
ProductSearchResult result = await cache.GetOrCreateAsync<ProductSearchResult>(
    cacheKey,
    async token => await productQueryRepository.SearchAsync(request, page, pageSize, token),
    tags: [ProductCache.Tag],
    cancellationToken: cancellationToken);

return PagedList<ProductResponse>.Create(result.Items, page, pageSize, result.TotalCount);
```

Rules:

- Name it `I{Entity}QueryRepository` with methods named for the operation (`SearchAsync`). Reads return response types, never entities. A stored procedure or a write that is easier in raw SQL goes behind the same kind of interface, as a named method.
- Don't add a query repository for reads LINQ handles well. Don't add generic CRUD repositories.
- Default `page = 1` and `pageSize = 10` when the input is ≤ 0.
- Return `PagedList<T>.Create(items, page, pageSize, totalCount)`. It lives in `Application/Abstractions/Paging/PagedList.cs` and exposes `Items`, `Page`, `PageSize`, `TotalCount`, `HasPreviousPage`, `HasNextPage`. Reuse it; don't create another paging type.
- The SQL rules (snake_case, parameters, whitelisted `ORDER BY`, a separate `COUNT(*)`) are in the Infrastructure guide.

---

## Caching

- Handlers inject **`HybridCache`** (from `Microsoft.Extensions.Caching.Abstractions`) directly. It is already an abstraction with a replaceable implementation, like `ILogger<T>`, so there is no wrapper port. Infrastructure registers the implementation (see its guide).
- **Cached queries** build the key inline in the `GetOrCreateAsync` call from the normalized values the query uses (`$"products:v3:{market}:{page}:{pageSize}:{sortColumn}:{sortOrder}:{categoryId}:{minPrice}:{maxPrice}"`, invariant culture; raise the version whenever the cached shape changes, because two releases share Redis during a deploy), never from raw request text, so two requests for the same page share an entry and random input can't flood the cache. Free text is the unbounded part of a key: `SearchProduct` skips the cache when a keyword or a specification filter (`spec`) is present. `GetProductFilters` is cached per category and market (`products:filters:v1:...`), under the product tag. They call `cache.GetOrCreateAsync(key, factory, tags: [ProductCache.Tag], cancellationToken: ...)`; the factory runs the query on a miss. Cached types must round-trip through `System.Text.Json` (public `init`/`set` properties).
- **Writes that affect cached data** call `await ProductCache.ClearAsync(cache, logger, cancellationToken);` **after** `SaveChangesAsync` (Add/Edit/Delete product, add and delete a picture, PlaceOrder, CancelOrder, CancelOrderAsAdmin, ExpireOrder). Infrastructure's `SampleCatalogSeeder` calls it too, after its commit, so the class is public. It calls `RemoveByTagAsync` and, if that throws, logs a warning instead of failing: the data is already saved, so the request succeeds and stale entries expire on their own. Give a new module its own tag constant.
- `HybridCache` has no cross-instance invalidation for the in-memory layer (see the root guide's Known Quirks).

---

## Auth use cases

- Register: `dbContext.Users.AnyAsync(user => user.Email == new Email(...))` duplicate check → `UserErrors.AlreadyExists`, then `IAuthService.HashPassword(password)`, then `User.Create(..., isAdmin: false)`. A `UniqueConstraintException` on save (two requests passed the check together) also returns `UserErrors.AlreadyExists`. The validator caps the password at 72 UTF-8 bytes (bcrypt limit).
- Login: load by email, then `IAuthService.VerifyPassword(password, hash)`; for an unknown email it calls `VerifyAgainstDummyHash` instead. A missing user **and** a wrong password both return `UserErrors.InvalidCredentials` (401), so the API never reveals whether an email is registered. If `NeedsRehash`, the new hash is saved. Then it issues `IJwtService.GetAccessToken(...)` plus a new refresh token (a `RefreshToken` row holding only the hash) and returns `AuthTokensResponse`.
- Refresh (`Users/Refresh`): hash the presented token and look it up. Unknown or expired: `UserErrors.InvalidRefreshToken` (401). Already revoked, or lost the conditional revoke to a concurrent request: revoke **all** of that user's refresh tokens, then 401. Otherwise revoke it and issue a new access and refresh token pair. Logout (`Users/Logout`) revokes the presented token and always succeeds.
- There is no password-change endpoint. When one is added it must revoke all of the user's refresh tokens.
- Never compare password hashes in a handler; always go through `VerifyPassword` (constant-time, handles legacy hashes).
