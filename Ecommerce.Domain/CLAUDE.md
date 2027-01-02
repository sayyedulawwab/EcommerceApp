# Ecommerce.Domain — Conventions

Pure domain model with **no project or package dependencies** (BCL only, e.g. `System.Net.HttpStatusCode` for error codes): no EF Core, no Dapper, no serialization attributes. Persistence mapping lives in `Ecommerce.Infrastructure/Configurations/`.

## Folder layout

```
Abstractions/   Entity<TId>, AggregateRoot<TId>, IHasDomainEvents, IDomainEvent, IDomainEventHandler<T>,
                Result, Result<T>, Error, ValidationError
Shared/         Money, Currency, Market (cross-aggregate value objects), ImageType (the picture formats and their size limit)
{Module}/       {Entity}.cs, {Entity}Id.cs, one file per value object, {Entity}Errors.cs,
                Events/{Entity}CreatedDomainEvent.cs
```

Modules: `Categories`, `Coupons`, `Products`, `Orders`, `Payments`, `Reviews`, `Shop`, `Users`.

---

## Entities

```csharp
public sealed class Product : AggregateRoot<ProductId>
{
    // 1. Private full constructor: every persisted field, passes id to base
    private Product(ProductId id, ProductName name, ProductDescription description, ProductPrices prices, int quantity, CategoryId categoryId, DateTime createdOnUtc) : base(id)
    {
        Name = name;
        // ...
        CreatedOnUtc = createdOnUtc;
    }

    // 2. Private parameterless constructor: EF Core materializes through it because ProductPrices is an owned type
    private Product()
    {
    }

    // 3. Properties: FK/business fields, then timestamps. All { get; private set; }
    public CategoryId CategoryId { get; private set; }
    public ProductName Name { get; private set; }
    public ProductPrices? Prices { get; private set; }
    public int Quantity { get; private set; }
    public DateTime CreatedOnUtc { get; private set; }
    public DateTime? UpdatedOnUtc { get; private set; }

    // 4. Static factory: generates the id, raises the created event
    public static Product Create(ProductName name, ProductDescription description, ProductPrices prices, int quantity, CategoryId categoryId, DateTime createdOnUtc)
    {
        var product = new Product(ProductId.New(), name, description, prices, quantity, categoryId, createdOnUtc);

        product.RecordDomainEvent(new ProductCreatedDomainEvent(product.Id));

        return product;
    }

    // 5. Static update: mutates and returns the same instance
    public static Product Update(Product product, ProductName name, /* ... */ DateTime updatedOnUtc)
    {
        product.Name = name;
        // ...
        product.UpdatedOnUtc = updatedOnUtc;

        return product;
    }
}
```

Rules:

- `public sealed class {Entity} : AggregateRoot<{Entity}Id>`. `Id` comes from the base class (`{ get; init; }`); don't redeclare it.
- **A private full constructor** (calls `: base(id)`) that EF Core also uses to materialize the entity. Add a private parameterless one (with `#pragma warning disable CS8618`) **only when the entity has an owned type** (`ProductPrices` on `Product`, `Money` on `Order` and `OrderItem`): EF Core can't bind an owned type through a constructor parameter.
- **All properties use `{ get; private set; }`.** State changes only through the entity's static/instance methods; external code never assigns properties.
- Properties are typed as **value objects and strongly typed IDs**, not primitives (`ProductName`, `Money`, `CategoryId`). Plain `int`/`bool`/`string` is fine where no VO exists (`Quantity`, `IsAdmin`, `PasswordHash`).
- **Timestamps:** `CreatedOnUtc` (`DateTime`) is set by `Create`. `UpdatedOnUtc` (`DateTime?`) is set by `Update`. Both are **passed in by the caller** (from `TimeProvider`); the domain never reads the clock.
- **`static Create(...)`** takes value objects plus `createdOnUtc`, generates the id with `{Entity}Id.New()`, raises `{Entity}CreatedDomainEvent`, and returns the entity. When the entity has rules beyond its value objects, `Create` returns `Result<{Entity}>` instead (`Product.Create` rejects a negative quantity with `ProductErrors.InvalidQuantity`; the price rules are in the `ProductPrices` value object). It also rejects more than 20 specifications, and the same specification name twice ignoring case.
- **`static Update({Entity} entity, ...)`** is the established pattern here. It takes the entity plus the mutable fields and `updatedOnUtc`, mutates the entity, and returns it (handlers reassign: `category = Category.Update(category, ...)`). `Product.Update` checks the same rules as `Product.Create` and returns `Result`, changing nothing on failure. `Product.Update` also takes `expectedQuantity`, the stock the caller saw, and returns `ProductErrors.StockChanged` when the product has another number. No `Update` touches `Id` or `CreatedOnUtc`. Match this shape for new entities.
- **Reference other aggregates by ID** (`Product.CategoryId`, `Review.ProductId`, `Review.UserId`, `Order.UserId`, `Payment.OrderId`). The one exception is `OrderItem.Product`, a navigation used for order responses. The price is copied into `OrderItem.UnitPrice` when the line is created, so a later price change doesn't change past orders. It is the price in the order's market (`ProductPrices.PriceIn(market)`).
- Factories may take a related aggregate when they need data from it (`Review.Create(Product product, ...)` stores `product.Id`).
- `ProductImage` is an aggregate of its own, not a child of `Product`, so adding one doesn't write the product's row. `ProductImage.Create` takes the product's other pictures and enforces the limit and the order. It raises no event.
- `ShopImage` is a picture of the shop itself, apart from products' pictures. `ShopContent` refers to it by ID. The opening picture (`OpeningPicture`: a wide picture, an optional phone one and at most 5 `PriceTag`s) is checked as one value and stored on `ShopContent`. A tag holds a product's ID and a position, never a name or a price, and its product may since have been deleted.

### Aggregates with children

`Order` owns `OrderItem`s:

- Children are added **only through the aggregate**: `Order.Create(userId, quote, checkout, couponId, utcNow)` makes an `OrderItem` for each line of the quote and takes `TotalPrice`, `Discount` and `DeliveryFee` from it, adding nothing up itself.
- **Invariant violations return `Result.Failure({Entity}Errors.X)`** (`OrderErrors.TotalChanged`, `OrderErrors.CannotCancel`); callers propagate the error. Don't throw for expected business failures.
- Children are exposed read-only: `public IReadOnlyList<OrderItem> OrderItems => _orderItems;` over a `private readonly List<OrderItem> _orderItems`, which EF Core maps by convention. Only `Create` adds to it.
- Methods that must only run inside a domain service are `internal` (`Order.Create`, `Order.Cancel`, `Order.CancelAsAdmin`, `Order.Deliver`, `Order.PaymentChanged`, `Order.MarkPaid`, `Payment.Start`, `Payment.CashReceived`, `Payment.Succeed`, `Flag`, `Close` and `Accept`), so a handler can't place or cancel an order without moving its stock and coupon use, deliver one without recording its cash, or mark one paid without a payment.
- `Order.Pack` and `Ship` change only the order, so they are public. Like `Deliver`, each moves it one step (`Placed` → `Packed` → `Shipped` → `Delivered`); the step it is already on succeeds and changes nothing.
- `Payment` is an aggregate of its own, not a child of `Order`, because an online order can have several attempts. `Payment.Start(...)` makes one: it holds the rules for when an order can be paid online (at most `MaxPerOrder` attempts), copies the order's total and gets a random reference of 30 characters. `IsDueToBeAsked(utcNow)` says whether to ask the gateway about a pending one now; `Asked` keeps when that was last done. `MarkRefunded` changes only the payment, so it is public.
- Child entities are also `sealed`, extend `Entity<{Child}Id>`, and have their own static `Create`.

### Domain services

A rule goes in a domain service in the module folder, not in an aggregate and not in the handler, when it works on more than one aggregate, depends on stored data outside them (such as a coupon's pricing rule), or is a business operation that no single aggregate owns.

- `Orders/OrderPlacementService.Place(userId, items, products, coupon, checkout, utcNow)` calculates the quote, turns its first problem into an error, compares the total with the one the customer was shown, then removes stock with `product.RemoveStock`, redeems the coupon and creates the order, returning `Result<Order>`. Everything is checked before anything changes.
- `Orders/OrderCancellationService.Cancel(order, products, coupon, utcNow)` cancels a placed order, gives each product its stock back and releases the coupon's redemption. `CancelAsAdmin` also takes a packed or shipped one. Neither cancels a paid order. `IsHoldOver(order, payments, window, utcNow)` says whether an online order nobody paid has to be cancelled now.
- `Orders/OrderDeliveryService.Deliver(order, utcNow)` delivers a shipped order. For a cash order it also marks the order paid and returns the `Payment` to save; otherwise, and when the order is already delivered, it returns `null`. A payment that pays an order marks it paid in the same save: both write the order's row, so a payment and a cancellation can't both win.
- `Orders/OrderPaymentService`:
  - `Start(order, earlierAttempts, window, utcNow)` starts an online attempt and writes the order's row (`Order.PaymentChanged`), so two starts, or a start and a cancellation, can't both be saved.
  - `Record(order, payment, transactions, utcNow)` applies the gateway's answer about one online attempt: `Succeeded` and the order paid, `Failed`, `Cancelled`, `NeedsAttention` with a reason, or nothing. An attempt that is a day old and not paid is `Failed`. `RiskHold` also writes the order's row, so the order isn't cancelled at the same moment. Deciding twice on the same answer changes nothing more.
  - `Accept(order, payment, note, utcNow)` lets an admin take a `RiskHold` payment as good, which pays the order.
- `Orders/OrderQuoteCalculator.Calculate(...)` says what a set of products costs in a market: lines, subtotal, discount, delivery fee, total and problems (`OrderQuote`). It changes nothing and returns no `Result`: what can't be ordered is a problem in the quote. It is the one place these amounts are added up: the quote and placing an order both use it.

- A service with no dependencies is a `static class` with static methods (the analyzers require it, CA1822/S2325). Make it an instance class only when it depends on something, such as an interface declared in the Domain.
- It works on loaded aggregates and returns `Result`. It doesn't load data, save or read the clock: the handler loads the aggregates, passes `timeProvider.GetUtcNow().UtcDateTime`, and saves.
- Each aggregate still enforces its own rules (`RemoveStock`: enough stock, `Coupon.Redeem`: period and usage limit). The service only decides the order of the calls.
- If a later step fails, earlier aggregates have already changed in memory. That's safe only because the handler doesn't save on a failure. A caller that saves anyway (an outbox, a shared unit of work) needs the service to check every step before changing anything.

---

## Strongly typed IDs

One file per ID:

```csharp
public record ProductId(Guid Value)
{
    public static ProductId New() => new(Guid.CreateVersion7());
}
```

Infrastructure maps them with `HasConversion(id => id.Value, value => new ProductId(value))`. Application converts at the boundary: `new ProductId(request.Id)` going in, `product.Id.Value` coming out.

---

## Value objects

All value objects are **records**. Each lives in its own file in the module folder, or in `Shared/` if it is reused. **A value object can't exist in an invalid state:** it has a private constructor and a `Create` that returns `Result<T>`. FluentValidation still checks the command first for a friendly 400, but the value object is what guarantees validity for every caller (another handler, the seeder, a test).

| Kind              | Shape                                                                                         | Examples                                    |
| ----------------- | --------------------------------------------------------------------------------------------- | ------------------------------------------- |
| Validated         | private constructor, `public static Result<T> Create(...)`, `public static readonly Error Invalid` on the type, `MaxLength` const for strings | `ProductName`, `ProductDescription`, `CategoryName`, `CategoryCode`, `FirstName`, `LastName`, `Email` (trimmed and stored lowercase, so the unique index catches case-only duplicates), `Comment`, `PaymentNote`, `Rating` (1–5), `ProductSpecification` (a name and a value, both trimmed; no colon in the name; a product keeps them as a list in the order given) |
| Smart enum        | private constructor, `static readonly` instances, `All`, a lookup that returns `Result<T>` (`FromCode(code)`, `FromName(name)`) | `Currency` (`Usd`, `Bdt`), `Market` (`Bangladesh` sells in BDT, `International` in USD), `ImageType` (in `Shared/`; JPEG, PNG, WebP; `Detect` reads a file's first bytes; `MaxSizeInBytes` is the limit of every picture) |
| Composite         | positional record with behavior                                                               | `Money(decimal Amount, Currency Currency)`  |
| Several values    | private constructor, `Result<T> Create(...)` that checks them together, errors in `{Entity}Errors` | `ProductPrices` (a BDT and a USD price, at least one set), `Address` (an order's, with its one error, `Invalid`, on the type; personal data: its `ToString` shows none of it) |

Validated VO template (from `ProductName`):

```csharp
public record ProductName
{
    public const int MaxLength = 200;

    public static readonly Error Invalid = new("ProductName.Invalid", "The product name is required and can't be longer than 200 characters", HttpStatusCode.BadRequest);

    private ProductName(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<ProductName> Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxLength)
        {
            return Result.Failure<ProductName>(Invalid);
        }

        return new ProductName(value);
    }
}
```

`Value` is `{ get; }`, not `init`, so a `with` expression can't bypass `Create`.

`Money.Add(other)` returns `Result<Money>` with `Money.CurrencyMismatch` when the currencies differ. Use `Money.Zero()` / `Money.Zero(currency)` and `IsZero()`. Amounts persist as `decimal(18, 2)`.

`Currency.FromCode(code)` returns `Result<Currency>` with `Currency.Unsupported` for an unknown code. No request carries a currency code today: the product endpoints take one price per currency.

**Result or exception:** an expected business outcome (invalid value, a rule that rejects the request, insufficient stock) returns `Result.Failure`. Throw only for what shouldn't happen: a bug, an invalid internal state, or an infrastructure failure. For example, reading `.Value` of a failed `Result` throws, and so does an invalid value read back from the database.

---

## Enums

Use explicit values starting at 1 (`OrderStatus.Placed = 1, ... Shipped = 7`). They are stored as integers by default, so never change a value or give a removed one to a new member (2 and 3 of `OrderStatus` were removed).

---

## Errors

One static class per entity, in the module folder:

```csharp
using System.Net;
using Ecommerce.Domain.Abstractions;

public static class ReviewErrors
{
    public static readonly Error NotEligible = new(
        "Review.NotEligible",
        "The review is not eligible because the order is not yet delivered",
        HttpStatusCode.BadRequest);
}
```

- Codes follow `"{Entity}.{Reason}"` (`Product.NotFound`, `User.AlreadyExists`, `Order.TotalChanged`, `Rating.Invalid`).
- The status is a `System.Net.HttpStatusCode`. Choose it by meaning: missing → `NotFound`, duplicate/state clash → `Conflict` (including `Product.InsufficientStock`: the request is valid but conflicts with the current stock), invalid input/rule → `BadRequest`, bad credentials → `Unauthorized`. If you use a status not yet mapped in `Ecommerce.API/Extensions/ErrorMappingExtensions.cs`, add it there (otherwise it becomes a 500).
- Application handlers return these instances, and domain unit tests assert equality against them.

---

## Domain events

```csharp
namespace Ecommerce.Domain.Products.Events;
public sealed record ProductCreatedDomainEvent(ProductId ProductId) : IDomainEvent;
```

- `sealed record`, past-tense name, lives in `{Module}/Events/`. It **carries IDs only**; handlers reload what they need.
- Raised **inside the entity** with `RecordDomainEvent(...)` (protected on `AggregateRoot<TId>`; only aggregate roots record events), typically in `Create`. Never raised from Application code.
- They are collected on the entity and dispatched by `ApplicationDbContext` **after** `SaveChangesAsync` succeeds (see the Infrastructure guide). An aggregate that is never saved (e.g. an order rejected for stock) dispatches nothing.
- Handlers implement `IDomainEventHandler<TEvent>` (`Task HandleAsync(T domainEvent, CancellationToken cancellationToken)`) and live in Application. Handled today: `UserCreatedDomainEvent` (welcome email) and `OrderPlacedDomainEvent` (raised in `Order.Create`, order confirmation email). `ProductCreated`, `CategoryCreated` and `ReviewCreated` have no handlers yet.

