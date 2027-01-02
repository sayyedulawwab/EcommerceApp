# Ecommerce.API — Conventions

HTTP layer: resource-based, versioned controllers that map request DTOs to commands/queries, invoke the handler, and map the `Result` to an HTTP response. It contains no business logic.

## Folder layout

```
Controllers/{Resource}/     {Resource}Controller.cs + {Verb}{Entity}Request.cs records
Controllers/IdResponse.cs   The { "id": "..." } body of a create, edit or delete
Extensions/                 ErrorMappingExtensions (Error → IActionResult), MiddlewareExtensions,
                            DevelopmentDatabaseExtensions (dev migrate + seed), ApplicationBuilderExtensions
Infrastructure/             ExceptionHandler (IExceptionHandler → 409 for ConcurrencyException, 413 or 400 for
                            BadHttpRequestException, else 500), ReadFormBeforeBindingAttribute (uploads),
                            ApiProblemDetails (the error body), RequestErrors, AuthorizationResultHandler (body of
                            401/403), InvalidModelStateResponse (400 for a request that can't be bound),
                            RequiredPropertiesTransformer (OpenAPI: non-nullable means required),
                            CountryCodesTransformer (OpenAPI: the country codes of an order address)
Middleware/                 CorrelationIdMiddleware (CorrelationId), CsrfHeaderMiddleware (X-CSRF on writes)
DependencyInjection.cs      AddPresentation()
Program.cs                  Host, logging, OpenTelemetry, versioning, pipeline
```

Resources: `auth`, `users`, `categories`, `products`, `product-images`, `orders`, `coupons`, `reviews`, `shop`, `payments`. `payments` has only what the payment gateway calls (`PaymentsController`, in `Controllers/Payments/`); a customer starts a payment under `orders`. `product-images` serves the picture files (`ProductImagesController`, in `Controllers/Products/`); pictures are added and deleted under `products/{id}/images`. What admins do with customers' orders is under `admin/orders` (`AdminOrdersController`, in `Controllers/Orders/`), how they close a payment that needs attention under `admin/payments` (`AdminPaymentsController`, in `Controllers/Payments/`), and what they do to the shop itself under `admin/shop` (`AdminShopController`, in `Controllers/Shop/`). The shop's own pictures are served under `shop/content/images`.

**Uploads** are read as `IFormFile`, not streamed. A picture upload sets `[RequestSizeLimit(ImageResultExtensions.UploadBodyLimit)]` (the file's limit plus room for the multipart envelope), and a picture is served with `this.ImageFile(file)`, which adds the caching and `nosniff` headers. An upload action also sets `[ReadFormBeforeBinding]`: model binding would report a body over the limit as a 400. A file over 64 KB is buffered in `/tmp`, which on the server is 64 MB, so about 12 uploads of 5 MB fit at once. A success that isn't JSON declares `typeof(Stream)` with its content types.

---

## Controllers

```csharp
[Route("api/v{v:apiVersion}/categories")]
[ApiController]
[Authorize]
public class CategoriesController() : ControllerBase
{
    [MapToApiVersion(1)]
    [HttpPut("{id}")]
    [ProducesResponseType(typeof(IdResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> EditCategory(Guid id, EditCategoryRequest request, ICommandHandler<EditCategoryCommand, Guid> handler, CancellationToken cancellationToken)
    {
        var command = new EditCategoryCommand(id, request.Name, request.Code);

        Result<Guid> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(new IdResponse(result.Value));
    }
}
```

Rules:

- **REST resource routes** use `[Route("api/v{v:apiVersion}/{resource-plural}")]` at class level. The verbs are `[HttpPost]` create, `[HttpGet]` list/search, `[HttpGet("{id}")]`, `[HttpPut("{id}")]`, `[HttpDelete("{id}")]`. Non-CRUD actions get a named sub-route (`[HttpPost("register")]`, `[HttpPost("login")]`).
- `public class {Resource}Controller() : ControllerBase`, with an empty primary constructor. There is **no shared base controller**.
- Attributes: `[ApiController]` always. `[Authorize]` at class level for protected resources, `[AllowAnonymous]` on public reads (category/product GETs, shop settings and content, the order quote, which answers 401 itself when an anonymous request sends a coupon). `AuthController` and `PaymentsController` are anonymous. Writes to products, categories and coupons, and everything under `admin/`, are `[Authorize(Roles = Roles.Admin)]` (`Application/Abstractions/Auth/Roles.cs`); login adds the role claim when `User.IsAdmin` is true. A signed-in customer gets 403.
- **`[MapToApiVersion(1)]` on every action.**
- **Inject the handler as an action parameter** (`ICommandHandler<TCommand, TResponse>` / `IQueryHandler<TQuery, TResponse>`); `[ApiController]` infers `[FromServices]`. Parameter order is route values, request body/query, handler, then `CancellationToken cancellationToken` last.
- Action names are `{Verb}{Entity}` (`AddProduct`, `GetProduct`, `SearchProduct`, `EditProduct`, `DeleteProduct`, `PlaceOrder`, `GiveReview`).
- **Map request → command/query explicitly** with `new XCommand(...)`. The route `id` goes into the command separately from the body.
- **Current user:** read `User?.FindFirst(ClaimTypes.NameIdentifier)`. If it's missing, return `RequestErrors.Unauthenticated.ToActionResult()`. Otherwise `Guid.Parse` it and pass it as the command's `UserId`. Never accept the user id from the request body.
- One `if (result.IsFailure) { return result.Error.ToActionResult(); }` block, then the success response.

### Declared responses (OpenAPI)

**Every new action declares its success and error types, on the method.** The document is generated while the API runs, at `/openapi/v1.json` in Development; no copy is committed. Swagger UI (`/swagger`) and Scalar (`/scalar`) render it, and clients can generate their types from it.

- Success: `[ProducesResponseType(typeof(T), StatusCodes.Status200OK, "application/json")]` with the status the action really returns, or `[ProducesResponseType(StatusCodes.Status204NoContent)]`.
- Errors: one `[ProducesResponseType(typeof(ApiProblemDetails), <status>, "application/problem+json")]` for each status the action can return. 400: it has a validator or binds a body, query or route value. 401: it needs a signed-in user or checks a credential. 403: it needs a role, or it isn't a GET (the CSRF header). 404 and 409: its handler or domain can fail that way, or it can lose a concurrent write. 429: rate limited. 415 and 500 are not declared.
- `RequiredPropertiesTransformer` marks every property that can't be null in C# as required, so a response property's nullability is part of the contract: make it nullable only when the API really sends null.
- `CountryCodesTransformer` lists the country codes of an order address as an enum, from `Countries` in the Domain. The validator enforces the list.

### Success responses

| Operation             | Response                                                                 |
| --------------------- | ------------------------------------------------------------------------ |
| Create (POST)         | 201: `Created(string.Empty, new IdResponse(result.Value))`. An order sent again (same `clientOrderId`): 200 with the first order's id |
| Get / list / search   | 200: `Ok(result.Value)`                                                   |
| Update (PUT)          | 200: `Ok(new IdResponse(result.Value))`                                   |
| Delete (DELETE)       | 200: `Ok(new IdResponse(result.Value))`; a picture: 204, no body          |
| A step of an order (cancel, pack, ship, deliver), closing a payment (refunded, accept) | 204, no body |
| Start a payment (`POST orders/{id}/payments`) | 200: `Ok(result.Value)`, the gateway's page as `redirectUrl` |
| The gateway's calls (`PaymentsController`) | `return`: 303 to the shop's page, no body; `ipn`: 200, no body |
| Register / Login, refresh, logout | 200: `Ok(new IdResponse(result.Value))` / 204 with the auth cookies set or cleared, no body |

### Error responses

Every failure is an RFC 9457 problem (`application/problem+json`) of type `ApiProblemDetails`: `ProblemDetails` plus `code` and, for validation only, `errors`. The same class describes the body in the OpenAPI document. `ErrorMappingExtensions.ToProblemDetails(this Error error)` is the **only** place `Error.Code` is mapped to HTTP, and it builds every error body the application writes. Three responses come from the framework instead, without a `code`: 415 for a wrong `Content-Type`, and an empty 404 or 405 when no route or method matches.

| `Error.Code` (`System.Net.HttpStatusCode`) | Status | `title`          |
| ------------------------------------------ | ------ | ---------------- |
| `BadRequest`                               | 400    | `Bad Request`    |
| `Unauthorized`                             | 401    | `Unauthorized`   |
| `Forbidden`                                | 403    | `Forbidden`      |
| `NotFound`                                 | 404    | `Not Found`      |
| `Conflict`                                 | 409    | `Conflict`       |
| `RequestEntityTooLarge`                    | 413    | `Content Too Large` |
| `TooManyRequests`                          | 429    | `Too Many Requests` |
| `ServiceUnavailable`                       | 503    | `Service Unavailable` |
| `InternalServerError` / any other          | 500    | `Server failure` |

- `type` links the RFC section for the status, `detail` is `Error.Description`, and `code` is `Error.Name` (`Category.NameAlreadyExists`), which clients branch on.
- A `ValidationError` fills `errors`: one `{ code, detail }` per failed rule, with the field name as `code`.
- A request that can't be bound (wrong JSON type, broken JSON, a bad query or route value) gets the same 400 from `InvalidModelStateResponse`: `code` is the field name (`Items[0].Quantity`) with a fixed text, or `Request.InvalidBody` when no field is known. Parser and model binding messages never reach the client.
- The authorization step's 401 and 403 have the codes `Request.Unauthenticated` and `Request.Forbidden` (`AuthorizationResultHandler`).
- If a domain error uses a status that isn't listed here, add a case to this switch; otherwise it is returned as 500.
- Unhandled exceptions go to `ExceptionHandler`. A `ConcurrencyException` is logged as a warning and becomes a 409 with code `Concurrency.Conflict`. A `BadHttpRequestException` (the server refused the request while reading it) is logged as information: 413 `Request.TooLarge`, or 400 `Request.InvalidBody`. Anything else is logged as an error and becomes a 500 with code `Server.Failure` and a fixed message: the exception message can contain SQL, table names or stack details, so it never reaches the client.

---

## Request DTOs

- `record` types in the controller's folder, named `{Verb}{Entity}Request`. **They are separate from Application commands** and are never passed to handlers directly.
- Simple requests use a positional record: `public record AddCategoryRequest(string Name, string Code);`.
- Requests with value-type fields that must be supplied use property records with `[JsonRequired]`, so a missing `decimal`/`int`/`Guid` isn't silently defaulted:
  ```csharp
  public record AddProductRequest
  {
      [JsonRequired] public string Name { get; init; }
      [JsonRequired] public decimal? PriceBdt { get; init; }
      [JsonRequired] public Guid CategoryId { get; init; }
  }
  ```
  On a nullable property `[JsonRequired]` means the field must be sent, though it may be `null` (the two product prices).
- Search/filter requests bind with `[FromQuery]` and use nullable properties for optional filters (`SearchProductRequest`).
- Nested line items are a second record in the same file (`PlaceOrderProductRequest` inside `PlaceOrderRequest.cs`). A record that two requests share has its own file (`ProductSpecificationRequest`).
- The products' `specifications` list is optional: left out or `null` saves an empty list, also on PUT. The controller passes a `null` item through for the validator to reject.
- An anonymous action that takes a list needs `[RequestSizeLimit]` (and a declared 413): a validator's item limit runs only after the whole body is read, and the server's own limit is about 28.6 MB. In the validator, the rules per item don't run on a list over its limit (`GetOrderQuoteQueryValidator`).
- JSON numbers must be sent as numbers: `"quantity": "5"` is a 400. `NumberHandling = Strict` is set in both the MVC and the HTTP `JsonOptions` (`DependencyInjection.cs`), because controllers read one and the OpenAPI generator the other.

---

## Program.cs & pipeline

- Service registration: `AddApplication()` → `AddPresentation()` → `AddInfrastructure(configuration)`, then `AddOpenApi()` and `AddApiVersioning(...)`.
- API versioning: default `1.0`, `ReportApiVersions`. The version is read from the URL segment only (`UrlSegmentApiVersionReader`), so a route without `v{n}` doesn't match. The API explorer uses `GroupNameFormat = "'v'V"` and `SubstituteApiVersionInUrl`.
- Development only: `app.UseApiDocumentation()` (the OpenAPI document, Swagger UI and Scalar; never expose them in another environment) and `app.PrepareDevelopmentDatabaseAsync()` (migrates, and adds users and coupons when there are no users). The sample products are seeded by Infrastructure's `SampleCatalogSeeder`, in any environment where `SampleData:SeedCatalog` is `true`.
- Middleware order (keep it): `UseMiddleware<CorrelationIdMiddleware>()` → `UseExceptionHandler()` → `UseMiddleware<CsrfHeaderMiddleware>()` → `UseAuthentication()` → `UseAuthorization()` → `MapControllers()`, then `MapHealthChecks("/health")`.
- `GET /health` is anonymous, unversioned and returns only `Healthy` (200), `Degraded` (200, Redis down: the API still serves from the database) or `Unhealthy` (503, PostgreSQL down): never details or exceptions. The checks (`DatabaseHealthCheck`, `RedisHealthCheck`) live in Infrastructure's `Health/`. The compose healthcheck and the deploy script rely on it.
- Don't add `public partial class Program;`. Since .NET 10 a source generator makes the top-level `Program` public, which is all `WebApplicationFactory<Program>` needs (analyzer ASP0027 flags the declaration as redundant).

---

## Logging & observability

- Logging is `Microsoft.Extensions.Logging` only. Don't add Serilog or another logging library: the default console provider covers `docker logs`, and the OpenTelemetry provider exports to OTLP with the trace and span IDs on every record. Levels come from the `Logging` section in `appsettings.json`.
- `builder.Logging.AddOpenTelemetry` sets `IncludeScopes` (so scope values such as `CorrelationId` are exported) and `IncludeFormattedMessage`.
- Request logs come from the ASP.NET Core traces and the `http.server.request.duration` metric, not from a per-request log line.
- `CorrelationIdMiddleware` opens an `ILogger.BeginScope` with `CorrelationId` from the `X-Correlation-Id` header, falling back to `TraceIdentifier`.
- OpenTelemetry covers traces (ASP.NET Core + HttpClient), metrics (ASP.NET Core, HttpClient, runtime) and logs. Each OTLP/HTTP-protobuf exporter is enabled only when its endpoint is configured: `Otlp:LogsEndpoint`, `Otlp:TracesEndpoint`, `Otlp:MetricsEndpoint`.
- Command/query logging already happens in Application's `LoggingHandlers`. Don't add per-action logging in controllers.

---

## Configuration

- `appsettings.json` has only environment-agnostic settings: `Logging` and `Shop:DeliveryFees` (per market; override with `Shop__DeliveryFees__{Market}`). `appsettings.Development.json` has `Otlp`, `Jwt` (`Issuer`, `Audience`), `ConnectionStrings` (`Database`, `Redis`), `SampleData` (`SeedCatalog`, off elsewhere) and `Storage` (`Provider`, `Azure:ConnectionString`, `Azure:Container`), using Docker service names (`database-postgres`, `cache-redis`, `otel-collector`, `storage-azurite`).
- Outside Development these must come from environment variables (`ConnectionStrings__Database`, `Jwt__SecretKey`, `Otlp__LogsEndpoint`, ...); without a connection string the host fails at startup. Without `Otlp:*` endpoints the OTLP exporters are simply off.
- The committed DB password is a dev value. **`Jwt:SecretKey` is committed nowhere**: set it with user secrets (`dotnet user-secrets set "Jwt:SecretKey" "<value>" --project Ecommerce.API`; generate one with `openssl rand -base64 48`) or `Jwt__SecretKey`. The host refuses to start with a missing key or one under 32 bytes. Never commit secrets.
- `/auth` endpoints (`AuthController`; each action has one `[EnableRateLimiting(...)]`: `credentials` for `register` and `login`, `tokens` for `refresh` and `logout`): `register`, `login`, `refresh`, `logout`. The API serves a browser frontend, so tokens travel only in cookies (`Controllers/Auth/AuthCookies.cs`, names in Infrastructure's `Auth/AuthCookieNames.cs`): login and refresh answer 204 and set `__Host-access_token` (`Path=/`, session cookie) and `__Secure-refresh_token` (`Path=/api/v1/auth`, expires with the token), both `HttpOnly`, `Secure`, `SameSite=Strict`. Never put a token in a response body. `JwtBearerOptionsSetup` reads the access token from the cookie only; an `Authorization` header is ignored. `refresh` and `logout` read the refresh cookie: refresh with no cookie is 401, a failed refresh clears both cookies, logout clears them and answers 204 for any token.
- CSRF (`Middleware/CsrfHeaderMiddleware.cs`, before authentication): every request other than GET, HEAD and OPTIONS must send `X-CSRF: 1`, or it gets 403 `Request.MissingCsrfHeader`. The only exemptions are a POST to exactly `/api/v1/payments/sslcommerz/return` or `/ipn` (`PaymentCallbackPaths`), which the payment gateway calls from its site: anonymous, and they believe nothing in the request (`PaymentsController`). Don't add another. Swagger UI adds the header through a request interceptor, Scalar through the prefilled `CsrfHeader` security scheme. Don't add CORS: the frontend is served from the same origin (behind nginx), and allowing other origins would let them send the header.
- Rate limiting (`Infrastructure/RateLimitingSetup.cs`, options in `RateLimitOptions.cs`): three sliding-window policies (6 segments, no queue), each partitioned per client IP. `payment-callbacks` (the gateway's return and notice together): `RateLimiting:PaymentCallbacks:PermitLimit` (60) per `WindowSeconds` (60). `credentials` (`register`, `login`): `RateLimiting:Credentials:PermitLimit` (5) per `WindowSeconds` (60). `tokens` (`refresh`, `logout`): `RateLimiting:Tokens:PermitLimit` (30) per `WindowSeconds` (60). They are separate so refresh traffic from users sharing an IP can't lock them out of login. Over the limit is 429 with `Retry-After`. There is no account lockout.
- Client IP behind nginx (`Infrastructure/ForwardedHeadersSetup.cs`): `X-Forwarded-For` is used only when the sender is listed in `ForwardedHeaders:KnownProxies` or `ForwardedHeaders:KnownNetworks` (CIDR), and only its last entry (`ForwardLimit = 1`). With nothing listed the middleware is off. `docker-compose.yml` lists `172.28.0.0/24`, the fixed subnet `infra.compose.yml` gives `ecommerce-network` (`TRUSTED_PROXY_NETWORK` overrides it). Without it every client would share the nginx address and one bucket.
