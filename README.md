# Ecommerce API

A REST API for an ecommerce platform: products, categories, orders, product reviews, and user registration/login with JWT authentication. It is a work in progress.

## Reading the Clean Architecture series?

The code for each part of the [Clean Architecture in .NET series](https://sayyedulawwab.com/blog/series/clean-architecture/) is at its own tag, `series-part-1` to `series-part-12`. `main` keeps changing after the series, so use the tag to follow an article:

```bash
git clone --branch series-part-1 https://github.com/sayyedulawwab/EcommerceApp.git
```

The tags are snapshots and don't get package upgrades. A security advisory published later can make a tag's restore fail with an error from NU1901 to NU1904. To build it anyway, for learning on your own machine, turn the check off for that build:

```bash
dotnet build EcommerceApp.slnx -p:NuGetAudit=false
```

Before you deploy a tag's code anywhere, upgrade the packages that the error names instead.

## Features

- **Products:** add, edit, delete, get by id (with its specifications, pictures and reviews), and search with filtering (also by specification), sorting, paging and Redis caching (HybridCache: in-memory in front of Redis, cleared by tag), and the specification filters of a category with a count per value
- **Product pictures:** up to 5 per product (JPEG, PNG or WebP, at most 5 MB), added and deleted by admins, readable by anyone
- **Categories:** add, edit, delete, list, and get by id
- **Orders:** ask what a cart costs in a market, place an order with an address for the signed-in user, paid on delivery or online (with an optional coupon), cancel it until it is packed, and list the user's own orders; an online order nobody pays is cancelled by itself; admins pack, ship, deliver and cancel orders
- **Payments:** delivering a cash order records the cash as a payment, returned with the order; an online order is paid on SSLCommerz's page (sandbox only) and recorded after the API has asked the gateway about it, which it also does by itself when nobody comes back; admins close the payments that need a look
- **Shop settings:** each market's currency, delivery fee and payment methods, readable by anyone
- **Shop content:** the shop's name, headline, footer, three Markdown pages and an opening picture with price tags on products, readable by anyone and edited by admins
- **Reviews:** rate (1–5) and comment on a product
- **Users:** register, log in and read the signed-in user's profile (bcrypt-hashed passwords, 15-minute JWT access tokens and rotating refresh tokens in HttpOnly cookies, a CSRF header check, per-IP sliding-window rate limits on `/auth`, emails stored lowercase)

## Technologies

- **.NET 10**, ASP.NET Core controllers, API versioning (`/api/v1/...`)
- **PostgreSQL** with **EF Core** (write side and migrations) and **Dapper** (read-side queries)
- **Redis** for caching
- **Amazon S3** or **Azure Blob Storage** for files (Azurite locally), behind `IFileStorage`, for product pictures and the shop's opening picture
- **FluentValidation**, **Scrutor** (handler registration and decorators)
- **Microsoft.Extensions.Logging** and **OpenTelemetry**, exported through an OTLP collector to Loki, Tempo and Prometheus, and viewed in Grafana
- **xUnit**, **Testcontainers**, **Respawn**, **ArchUnitNET**
- **Docker** / Docker Compose, with nginx as a reverse proxy

**Architecture:** Clean Architecture, Domain-Driven Design, and CQRS through lightweight custom command/query handler interfaces (no MediatR).

```
Ecommerce.Domain                 Entities, value objects, domain events
Ecommerce.Application            Commands, queries, handlers, validators, decorators, IApplicationDbContext
Ecommerce.Infrastructure         EF Core, Dapper query repositories, Redis cache, file storage, JWT, password hashing
Ecommerce.API                    Controllers, error mapping, middleware, startup
Ecommerce.Domain.UnitTests       Domain rules (no database, no mocks)
Ecommerce.Application.UnitTests  Validator rules (no database, no mocks)
Ecommerce.ArchitectureTests      Layer dependency rules (ArchUnitNET)
Ecommerce.IntegrationTests       HTTP tests against PostgreSQL in Docker
```

## Getting Started

Prerequisites: the .NET 10 SDK and Docker Desktop.

1. Copy `.env.example` to `.env.dev` and fill in the values. `.env.*` files are ignored by git, so the secrets stay on your machine. `JWT_SECRET_KEY` has no default and must be at least 32 bytes; the API will not start without it. Generate one with `openssl rand -base64 48`. To run the API on the host with `dotnet run` instead, store the key with `dotnet user-secrets set "Jwt:SecretKey" "<value>" --project Ecommerce.API`.

2. Start the infrastructure (PostgreSQL, Redis, Azurite for file storage, and the observability stack). This also creates the shared Docker network:

   ```bash
   docker compose -f infra.compose.yml --env-file .env.dev up -d
   ```

   `ecommerce-network` has a fixed subnet, `172.28.0.0/24`, and the API believes `X-Forwarded-For` only from that range. A network created before this change has a random subnet and keeps it, so remove and recreate it once (this stops the infrastructure and deletes nothing in the named volumes):

   ```bash
   docker compose -f docker-compose.yml -f docker-compose.override.yml --env-file .env.dev down
   docker compose -f infra.compose.yml --env-file .env.dev down
   docker network rm ecommerce-network
   docker compose -f infra.compose.yml --env-file .env.dev up -d
   ```

   If `172.28.0.0/24` clashes with a network you already use, change the subnet in `infra.compose.yml` and set `TRUSTED_PROXY_NETWORK` in `.env.dev` to the same value.

3. Build and start the API:

   ```bash
   docker compose -f docker-compose.yml -f docker-compose.override.yml --env-file .env.dev up --build
   ```

   Or open the solution in Visual Studio and run the **Docker Compose** profile, which reads `.env.dev` (set in `docker-compose.dcproj`) and attaches the debugger to `ecommerce-api`.

   Infrastructure is its own compose project (`ecommerce-infra`), so stopping or rebuilding the API leaves PostgreSQL, Redis, Azurite and the observability stack running. Stop it with `docker compose -f infra.compose.yml down`.

4. The API is available at `http://localhost:5000` (direct) and `http://localhost:8080` (through nginx). In Development the API documentation is at `/scalar` (Scalar) and `/swagger` (Swagger UI), both on top of the OpenAPI document at `/openapi/v1.json`, and Grafana runs at `http://localhost:3000`.

> In Development, the API applies migrations on start, adds users and coupons when the `users` table is empty, and fills an empty `products` table with the [sample catalog](Ecommerce.Infrastructure/Data/SampleCatalog/SOURCES.md): 48 products in 12 categories with pictures, and the home page's opening picture. A restart keeps your data. Outside Development the catalog is seeded only when `SampleData:SeedCatalog` is `true`, and no users are added. Its names, prices and details are sample data; the pictures' authors and licences are in that file. To start from a clean database, remove the Postgres volume (`docker compose -f infra.compose.yml --env-file .env.dev down -v`). Seeded users have the password `test1234`. `admin@ecommerce.test` is an admin and `customer@ecommerce.test` is a customer.

## Deploying

Pull requests are built and tested by GitHub Actions. After a merge to `main`, an Azure DevOps pipeline runs on an agent on the server itself: it builds the API image and an EF Core migration bundle image there, deploys **staging** automatically, and deploys **production** when you start that stage. Each deploy runs the migrations, starts the new container next to the running one, switches Traefik over once `GET /health` passes (no downtime), smoke-tests it, and goes back to the previous release if anything fails. Nothing connects to the server from outside. See [deploy/README.md](deploy/README.md) for the setup.

`GET /health` is anonymous and answers `Healthy` (200), `Degraded` (200: Redis is down, so the API serves from the database, more slowly) or `Unhealthy` (503: PostgreSQL is down).

## Running the Tests

```bash
# Domain unit tests
dotnet test --project Ecommerce.Domain.UnitTests/Ecommerce.Domain.UnitTests.csproj

# Validator unit tests
dotnet test --project Ecommerce.Application.UnitTests/Ecommerce.Application.UnitTests.csproj

# Architecture tests
dotnet test --project Ecommerce.ArchitectureTests/Ecommerce.ArchitectureTests.csproj

# Integration tests (Docker must be running)
dotnet test --project Ecommerce.IntegrationTests/Ecommerce.IntegrationTests.csproj
```

## API Endpoints

All routes are versioned, and the version is read only from the URL (`/api/v1/...`). Endpoints marked 🔒 require the access token cookie that `/api/v1/auth/login` sets. Endpoints marked 🛡️ also require an admin: a customer gets 403.

The API is built for a browser frontend served from the same origin. Tokens never appear in a response body: login and refresh set them as `HttpOnly`, `Secure`, `SameSite=Strict` cookies, and the browser sends them back on its own. Every request other than GET must also send the header `X-CSRF: 1`, or it gets 403; the only exceptions are the two POST addresses the payment gateway comes back to (Orders below). In Scalar or Swagger UI, call login first; both add the header for you.

### Auth

| Method | Route                    | Description                                   |
| ------ | ------------------------ | --------------------------------------------- |
| POST   | `/api/v1/auth/register`  | Register a user; returns the new user id      |
| POST   | `/api/v1/auth/login`     | Log in; sets the access and refresh token cookies (204) |
| POST   | `/api/v1/auth/refresh`   | Rotate the refresh token cookie and set a new access token cookie (204) |
| POST   | `/api/v1/auth/logout`    | Revoke the refresh token and clear both cookies (204) |

```json
POST /api/v1/auth/register
{ "firstName": "John", "lastName": "Doe", "email": "john.doe@example.com", "password": "Password123!" }
```

### Users

| Method | Route                   | Description                                                     |
| ------ | ----------------------- | --------------------------------------------------------------- |
| GET    | `/api/v1/users/me` 🔒   | Get the signed-in user: `id`, `firstName`, `lastName`, `email`, `isAdmin` |

The tokens are in `HttpOnly` cookies that page scripts can't read, so this is how a frontend finds out who is signed in. `isAdmin` is read from the database, but admin endpoints check the role in the access token. After the flag changes, the two can differ until the token is refreshed (at most 15 minutes). A valid token whose user no longer exists gets 401 `User.NoLongerExists`.

### Products

| Method | Route                    | Description                                                    |
| ------ | ------------------------ | -------------------------------------------------------------- |
| GET    | `/api/v1/products`       | Search products (paged)                                         |
| GET    | `/api/v1/products/filters` | The specification names and values of a category, with counts |
| GET    | `/api/v1/products/{id}`  | Get a product with its specifications, pictures and reviews     |
| POST   | `/api/v1/products` 🛡️    | Add a product                                                   |
| PUT    | `/api/v1/products/{id}` 🛡️ | Edit a product                                                |
| DELETE | `/api/v1/products/{id}` 🛡️ | Delete a product and its pictures (409 if it has been ordered) |
| POST   | `/api/v1/products/{id}/images` 🛡️ | Add a picture (`multipart/form-data`, field `file`); returns `{ id, url }` |
| DELETE | `/api/v1/products/{id}/images/{imageId}` 🛡️ | Delete a picture (204)                     |
| GET    | `/api/v1/product-images/{imageId}` | The picture's file                                    |

Both product reads carry `images`, a list of `{ id, url }` in upload order: the first is the main picture, and changing the order means deleting and uploading again. `url` is relative to the API's origin. A picture is a JPEG, PNG or WebP file of at most 5 MB, judged by its first bytes, never by its name or the content type sent. Errors: 400 for another kind of file, 413 when it is too large, 409 for a sixth picture, 503 while file storage is down. Two uploads for one product at the same moment can also collide, and one gets a 409, so upload one after another. A picture never changes under its address, so it is served as cacheable for a year. Pictures are published exactly as uploaded, metadata included, and a phone photo can hold the place it was taken: remove that before uploading.

Staging and production store files in S3 once it is set up ([deploy/README.md](deploy/README.md#file-storage-s3)). Until then a valid upload (of a product's or the shop's picture) answers 503 there, and reading a picture answers 404 because there is none.

Search query parameters: `page`, `pageSize`, `categoryId`, `minPrice`, `maxPrice`, `keyword` (case-insensitive name match), `sortColumn` (`Name`, `PriceAmount`, `CreatedOnUtc`), `sortOrder` (`asc`, `desc`) and `market` (`Bangladesh` or `International`, matched exactly).

With `market`, the list holds only products with a price in that market (BDT for `Bangladesh`, USD for `International`), and `minPrice`, `maxPrice` and the `PriceAmount` sort use that price. Without it, every product is listed, and `minPrice`, `maxPrice` or `sortColumn=PriceAmount` is a 400. Each product comes with both prices either way.

`spec` filters by specification, as `name:value`, and can be repeated up to 10 times: `spec=Colour:Red&spec=Colour:Blue&spec=Capacity:1.7%20L`. Values of the same name are alternatives, and every name must match. The first colon separates the two, so a value may contain one. Names and values are matched exactly, case included.

`GET /api/v1/products/filters?categoryId=&market=` answers `[{ name, values: [{ value, count }] }]` for one category: at most 8 names, the most used first, with at most 20 values each, and equal counts in text order. `categoryId` is required, and an unknown one gives an empty list. With `market`, only products with a price in it are counted.

```json
POST /api/v1/products
{
  "name": "Laptop",
  "description": "High-performance laptop.",
  "priceBdt": 120000,
  "priceUsd": 1099.99,
  "quantity": 50,
  "categoryId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "specifications": [
    { "name": "Memory", "value": "16 GB" },
    { "name": "Screen", "value": "14 inch" }
  ]
}
```

`specifications` is optional: up to 20 `name` and `value` pairs of text, returned by `GET /api/v1/products/{id}` in the order given (the list doesn't carry them). A name is at most 40 characters without a colon, a value at most 100, spaces at both ends are removed, and a product can't have the same name twice (ignoring case). `PUT` replaces the list, so leaving it out empties it.

`PUT` also needs `expectedQuantity`, the stock the product had when it was loaded: `quantity` replaces the stock, and orders may have taken some since. When the stock is no longer that number, the answer is 409 `Product.StockChanged` and nothing is saved.

A product has a price in Bangladeshi taka (`priceBdt`), in US dollars (`priceUsd`), or both. Adding and editing need both fields in the body, and `null` means no price in that currency. At least one must be set, greater than 0, with at most 2 decimal places.

### Shop

| Method | Route                   | Description                                        |
| ------ | ----------------------- | -------------------------------------------------- |
| GET    | `/api/v1/shop/settings` | Currency, delivery fee and payment methods per market |
| GET    | `/api/v1/shop/content` | The shop's name, headline, footer text, its about, delivery and returns pages, and the opening picture |
| PUT    | `/api/v1/admin/shop/content` 🛡️ | Change them |
| POST   | `/api/v1/admin/shop/content/images` 🛡️ | Upload a picture for the content (`multipart/form-data`, field `file`); returns `{ id, url }` |
| GET    | `/api/v1/shop/content/images/{imageId}` | The picture's file |

`PUT` replaces all six texts and the opening picture, and needs the `version` that `GET` returned with them. When the content was saved since, the answer is 409 `Content.Changed` and nothing is saved. The pages are Markdown, stored as typed: the API makes no HTML of them, so a client that renders them must not let HTML in them run. The name is at most 60 characters, the headline 120, the footer text 300 and each page 10,000; only the name and the headline are required. A new database starts with sample texts and no opening picture; seeding the sample catalog adds one.

The opening picture is the large picture of the home page, with price tags that lead to products. `PUT` takes it as `openingPicture`, which must be sent and is `null` for none:

```json
"openingPicture": {
  "imageId": "…",
  "phoneImageId": "…",
  "tags": [ { "productId": "…", "x": 89, "y": 19, "phoneX": 77, "phoneY": 41 } ]
}
```

Upload each picture first; the same file rules and errors as for product pictures apply. `phoneImageId` is a second picture for narrow screens and may be `null`. Positions are percentages (0 to 100) of the picture's width and height, and `phoneX` and `phoneY` are required exactly when there is a phone picture. At most 5 tags, one per product. An unknown picture or product is a 400 that names the field. `GET` answers with `openingPicture` as `null` or `{ image: { id, url }, phoneImage, tags }`, where each tag also carries the product's `name`, `priceBdt` and `priceUsd` as they are now (`null` for a market without a price). The tag of a deleted product is left out, so send only the tags `GET` returned. A picture that a save stops using is deleted; one uploaded and never saved stays.

Settings:

```json
[
  { "market": "Bangladesh", "currency": "BDT", "deliveryFee": 100, "paymentMethods": ["CashOnDelivery"] },
  { "market": "International", "currency": "USD", "deliveryFee": 20, "paymentMethods": [] }
]
```

The payment methods are `CashOnDelivery` and `Online`. Every market offers `Online` once the payment gateway is set up (below); without it, an empty list means the market has no way to pay. The fees are in `appsettings.json` and can be changed with the environment variables `Shop__DeliveryFees__Bangladesh` and `Shop__DeliveryFees__International`, set on the API's process or container. A fee is 0 or more, with at most 2 decimal places; the API doesn't start with a missing or invalid one.

The quote and placing an order below both use these settings.

**Online payment** uses [SSLCommerz](https://developer.sslcommerz.com), and only its sandbox, which moves no money. It is off until these are set, as environment variables on the API's process or container, or as user secrets. `docker-compose.yml` passes none of them, so with Docker add them to the API's `environment` in a compose file of your own that isn't committed:

| Variable | Meaning |
| -------- | ------- |
| `SslCommerz__StoreId`, `SslCommerz__StorePassword` | a sandbox store |
| `Payments__ShopUrl` | required with a store: the shop's address, such as `https://shop.example.com`, which serves this API under `/api` |
| `SslCommerz__GatewayUrl` | optional: `https://sandbox.sslcommerz.com` is the default and the only address accepted |
| `Payments__MinimumAmountBdt`, `Payments__MinimumAmountUsd` | optional: the smallest total paid online, default 10 and 1 |
| `Payments__WindowMinutes` | optional: how long after an order is placed a payment can still be started, and how long an unpaid online order is kept before it is cancelled; 1 to 1440, default 30 |

With a store set, the API refuses to start when the gateway address isn't the sandbox or the shop's address is missing. The gateway gets the amount, the currency, a random reference and a made-up customer, never the order's name, address, phone or email.

### Categories

| Method | Route                      | Description         |
| ------ | -------------------------- | ------------------- |
| GET    | `/api/v1/categories`       | List categories     |
| GET    | `/api/v1/categories/{id}`  | Get a category      |
| POST   | `/api/v1/categories` 🛡️    | Add a category      |
| PUT    | `/api/v1/categories/{id}` 🛡️ | Edit a category   |
| DELETE | `/api/v1/categories/{id}` 🛡️ | Delete a category (409 if it has products) |

```json
POST /api/v1/categories
{ "name": "Electronics", "code": "ELEC" }
```

### Orders

| Method | Route               | Description                              |
| ------ | ------------------- | ---------------------------------------- |
| GET    | `/api/v1/orders` 🔒 | Search the signed-in user's orders       |
| POST   | `/api/v1/orders` 🔒 | Place an order for the signed-in user    |
| POST   | `/api/v1/orders/quote` | What a cart costs in a market; changes nothing |
| POST   | `/api/v1/orders/{id}/cancel` 🔒 | Cancel a placed order: stock and the coupon use are given back |
| POST   | `/api/v1/orders/{id}/payments` 🔒 | Start paying an online order: answers the gateway's page as `redirectUrl` |
| GET    | `/api/v1/orders/{id}` 🔒 | Get one of the signed-in user's orders; an admin gets any order |
| GET    | `/api/v1/admin/orders` 🛡️ | Search all customers' orders           |
| POST   | `/api/v1/admin/orders/{id}/pack` 🛡️ | Mark a placed order packed |
| POST   | `/api/v1/admin/orders/{id}/ship` 🛡️ | Mark a packed order shipped |
| POST   | `/api/v1/admin/orders/{id}/deliver` 🛡️ | Mark a shipped order delivered, recording the cash of a cash order |
| POST   | `/api/v1/admin/orders/{id}/cancel` 🛡️ | Cancel an unpaid order that isn't delivered |

```json
POST /api/v1/orders
{
  "market": "Bangladesh",
  "items": [
    { "productId": "3fa85f64-5717-4562-b3fc-2c963f66afa6", "quantity": 2 }
  ],
  "couponCode": "WELCOME10",
  "paymentMethod": "CashOnDelivery",
  "address": {
    "fullName": "Ayesha Rahman",
    "phone": "01700000000",
    "line1": "12 Lake Road",
    "city": "Dhaka",
    "postalCode": "1205",
    "country": "BD"
  },
  "expectedTotal": 10000,
  "clientOrderId": "0198a1f0-6c1e-7b3a-9d2f-4e5a6b7c8d9e"
}
```

**Changed for clients:** `items` replaces `orderItems`, and `market`, `paymentMethod`, `address`, `expectedTotal` and `clientOrderId` are required.

`clientOrderId` is a GUID the client makes once for each order, when checkout opens, and sends again with every retry. The first request is answered 201 with the order's `id`. The same user sending the same `clientOrderId` again gets 200 with that `id` and nothing is placed, even if the price, the stock or the coupon has changed since. So a new order needs a new one. The repeat must still be a valid request (400 otherwise).

`couponCode`, `line2` and `postalCode` are optional. The limits are 100 characters for `fullName` and `city`, 20 for `phone` and `postalCode`, and 200 for each address line.

- Prices are the ones in the market's currency. The amounts are calculated as for the quote below, and `expectedTotal` is the total the customer was shown: when a price, the coupon or the delivery fee has moved since, the answer is 409 `Order.TotalChanged` and nothing is placed.
- `Bangladesh` delivers to the country `BD` only, `International` to every other ISO 3166-1 alpha-2 code (400 on `address.country`).
- The payment method must be one the market offers (`GET /api/v1/shop/settings`), otherwise 400 `Order.PaymentMethodNotAvailable`. An `Online` total below the smallest one the gateway setup allows is 400 `Order.BelowOnlineMinimum`.
- A product with no price in the market is 400 `Product.NotSoldInMarket`. Not enough stock is 409. The same product sent twice is added up, and an order holds at most 100 items.
- A coupon takes a percentage off the products, not the delivery fee, is valid for a period, and can be used a limited number of times. Development seeds `WELCOME10` and `FLASH25`.

`GET /api/v1/orders`, `GET /api/v1/orders/{id}` and `GET /api/v1/admin/orders` return an order in the same shape, with its `userId`, `market`, `paymentMethod`, `deliveryFee` and `address`. Another customer's order is 404 `Order.NotFound`, like one that doesn't exist. `totalPriceAmount` is the products minus the discount plus the delivery fee. An order placed before orders had an address has `address: null`, cash on delivery, no fee, and the market of its currency.

The quote says what a cart costs before it is ordered. It takes no stock and counts no coupon use, so it needs only the `X-CSRF: 1` header, and a signed-in user when it has a `couponCode` (401 otherwise):

```json
POST /api/v1/orders/quote
{
  "market": "Bangladesh",
  "items": [
    { "productId": "01a2c7b5-97e2-7bb7-ac55-0ea1eb371089", "quantity": 1 },
    { "productId": "01a2c7b5-98b6-7b9a-871b-2b6ee8676121", "quantity": 2 }
  ],
  "couponCode": "WELCOME10"
}
```

```json
200 OK
{
  "lines": [
    { "productId": "01a2c7b5-97e2-7bb7-ac55-0ea1eb371089", "name": "Mechanical Keyboard", "quantity": 1, "unitPrice": 5500.00, "stock": 10, "lineTotal": 5500.00 },
    { "productId": "01a2c7b5-98b6-7b9a-871b-2b6ee8676121", "name": "Wireless Mouse", "quantity": 2, "unitPrice": 1250.25, "stock": 3, "lineTotal": 2500.50 }
  ],
  "subtotal": 8000.50,
  "discount": 800.05,
  "deliveryFee": 100,
  "total": 7300.45,
  "currency": "BDT",
  "problems": []
}
```

The same product sent twice is added up into one line. A request holds at most 100 items, and its body at most 64 KB. A line that can't be ordered is still listed, is left out of the totals, and is named in `problems` as `{ "code", "productId" }`: `NotFound`, `NotSoldInMarket` (no price in the market's currency) or `InsufficientStock`. A coupon that can't be used adds `CouponInvalid` with a null `productId`. When no line counts, the discount and the delivery fee are 0.

An order moves `Placed` → `Packed` → `Shipped` → `Delivered`, one step at a time, or becomes `Cancelled`. Each admin step answers 204, also when it is sent again for the step the order is on, and 409 `Order.InvalidStatusChange` when it skips a step or goes back. Two changes to one order at the same moment: one gets 409 `Concurrency.Conflict` and can send it again. Packing is also 409 for an online order that isn't paid (`Order.NotPaid`) and for an order without an address (`Order.NoAddress`), which can only be cancelled. A customer can cancel only while the order is `Placed`; an admin can also cancel a packed or shipped one, for example when the delivery was refused. A paid order can't be cancelled, because there are no refunds (409 `Order.CannotCancel`). Orders carry `paidOnUtc`, `packedOnUtc`, `shippedOnUtc`, `deliveredOnUtc` and `cancelledOnUtc`, each null until then.

Delivering a cash-on-delivery order records the cash collected: the order gets `paidOnUtc` and one payment for its total. Orders also return `payments`, oldest first, each with `id`, `status`, `reason`, `gatewayId`, `note`, `amount`, `currency` and `createdOnUtc`. The statuses are `Pending`, `Succeeded`, `Failed`, `Cancelled`, `NeedsAttention` and `Refunded`. `reason` (why the shop has to look at a payment), `gatewayId` (the gateway's id of it) and `note` (what the admin who closed it wrote) are for admins: they are null in a customer's answers, where the status `NeedsAttention` says that the shop is looking at it. An admin gets them from `/admin/orders` and from an order read by id, not from their own list at `/orders`. A cash order has no payment until it is delivered.

`POST /api/v1/orders/{id}/payments` starts one attempt to pay an online order and answers `{ "redirectUrl": "..." }`, the page to send the browser to. The attempt is `Pending`, for the order's total. It is 409 when the order is paid on delivery (`Order.NotPayableOnline`), already paid (`Order.AlreadyPaid`), cancelled (`Order.Cancelled`), older than the payment window (`Order.PaymentWindowClosed`) or had 5 attempts already (`Order.TooManyPaymentAttempts`; one without a page counts too), 404 `Payment.NotAvailable` when no gateway is set up, and 503 `Payment.GatewayUnavailable` when the gateway gave no page: the order stays, and asking again makes a new attempt.

The gateway comes back to two anonymous addresses, both form posts of at most 64 KB, together limited to 60 calls a minute per IP (`RateLimiting__PaymentCallbacks__PermitLimit`). They must be reachable through the shop's address; the gateway can't send its notice to `localhost`.

| Method | Route | Description |
| ------ | ----- | ----------- |
| POST   | `/api/v1/payments/sslcommerz/return` | The customer's browser after paying: answers 303 to the shop's `/orders/{id}`, or `/orders` for an unknown reference |
| POST   | `/api/v1/payments/sslcommerz/ipn` | The gateway's own notice: answers 200 |

Anyone can post to them, so nothing they send is believed: only `tran_id`, our reference, is read, and the API then asks the gateway about that payment. Calling them again, or both at once, records nothing twice. What the gateway answers becomes:

- Paid, with the asked amount and currency: the payment is `Succeeded` and the order gets `paidOnUtc`, in one save.
- Failed or cancelled: recorded as such, and the customer can start another attempt. Still open, unknown or no answer: nothing changes.
- Paid, but something is off: `NeedsAttention`, with the `reason` `LatePayment` (the order was cancelled), `DuplicatePayment` (paid a second time), `AmountMismatch` or `RiskHold` (the gateway flagged it). The order is not marked paid, except that of two payments under one reference a sound one still pays it.

A customer can pay and close the tab, and the gateway's notice may never arrive. So once a gateway is set up, the API itself asks about every `Pending` payment, also one of a cancelled order: every minute in the payment's first hour, then once an hour. Nothing else has to be scheduled. A payment that is a day old and still isn't paid becomes `Failed` with the gateway's next answer.

An online order that nobody pays is then cancelled, and its stock and coupon use come back: 30 minutes (`Payments__WindowMinutes`) after it was placed, or after its latest payment started, so after twice that time at most. While the gateway doesn't answer about one of its payments, the order waits, and the API asks again every minute. An order with a `RiskHold` payment waits for an admin, and cash orders are never cancelled this way.

An admin closes a payment that is `NeedsAttention`, with `{ "note": "..." }` of 1 to 500 characters. Both answer 204, and neither moves money or calls the gateway: the refund itself is made in the gateway's own panel. The payment keeps its `reason`.

| Method | Route | Description |
| ------ | ----- | ----------- |
| POST   | `/api/v1/admin/payments/{id}/refunded` 🛡️ | Record that the money was sent back: the payment is `Refunded` |
| POST   | `/api/v1/admin/payments/{id}/accept` 🛡️ | Take a `RiskHold` payment as good: it is `Succeeded` and its order is paid |

A payment with another status is 409 `Payment.NoAttentionNeeded`, and an unknown one 404 `Payment.NotFound`. Accepting is also 409 for another reason (`Payment.CannotAccept`), for an order another attempt already paid (`Order.AlreadyPaid`) and for a cancelled one (`Order.Cancelled`).

An order paid online can be packed, and can't be cancelled.

**Changed for clients:** the statuses `StockConfirmed` and `Paid`, which no order ever had, are gone; a paid order is one with `paidOnUtc`.

Order search query parameters, all optional: `status` (`Placed`, `Packed`, `Shipped`, `Delivered` or `Cancelled`), `from` and `to` (ISO 8601 with an offset, filtering on the order date), `page` (default 1), `pageSize` (default 10, at most 100), `sortColumn` (`CreatedOnUtc` or `TotalPrice`) and `sortOrder` (`asc` or `desc`, default `desc`). The result is paged like the product search.

`GET /api/v1/admin/orders` lists all customers' orders, newest first. Its query parameters, all optional and combined with each other: `status` as above; `paid` (`true` for orders with `paidOnUtc`, `false` for those without); `needsAttention` (`true` for orders with at least one `NeedsAttention` payment, `false` for those with none); `page` and `pageSize` as above.

### Coupons

| Method | Route                       | Description                                         |
| ------ | --------------------------- | --------------------------------------------------- |
| GET    | `/api/v1/coupons` 🛡️        | List coupons with their usage                       |
| POST   | `/api/v1/coupons` 🛡️        | Add a coupon                                        |
| PUT    | `/api/v1/coupons/{id}` 🛡️   | Change the discount, period or usage limit          |
| DELETE | `/api/v1/coupons/{id}` 🛡️   | Delete a coupon (409 if an order has used it)       |

```json
POST /api/v1/coupons
{ "code": "SUMMER-20", "percentOff": 20, "startsOn": "2026-06-01T00:00:00Z", "expiresOn": "2026-07-01T00:00:00Z", "maxRedemptions": 100 }
```

Codes are stored in upper case and can't change. The usage limit is shared by all customers and can't be set below the uses so far.

### Reviews

| Method | Route                | Description          |
| ------ | -------------------- | -------------------- |
| POST   | `/api/v1/reviews` 🔒 | Review a product     |

```json
POST /api/v1/reviews
{ "productId": "3fa85f64-5717-4562-b3fc-2c963f66afa6", "rating": 5, "comment": "Highly recommended!" }
```

### Errors

A failed request returns an RFC 9457 `ProblemDetails` body (`application/problem+json`) with the matching HTTP status: 400 (validation or a request that can't be read, with a list of `{ code, detail }` in `errors`), 401 (not signed in, or invalid credentials), 403 (not allowed, or no `X-CSRF` header), 404 (not found), 409 (conflict, e.g. email already registered, or `Concurrency.Conflict` when another request changed the same data), 413 (the body or the picture is too large), 429 (rate limited), 503 (file storage or the payment gateway is unavailable), or 500 (`Server.Failure`). The `code` field holds the error name, such as `Product.NotFound`, and is what clients should match on. The framework answers a wrong `Content-Type` (415) without a `code`, and an unknown route (404) or method (405) without a body. Numbers in a request body must be JSON numbers: `"5"` in place of `5` is a 400.

The OpenAPI document (`/openapi/v1.json`, Development only) describes every success and error body, so clients can generate their types from it.
