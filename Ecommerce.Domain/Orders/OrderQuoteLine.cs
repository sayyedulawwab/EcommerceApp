using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.Orders;

// One product, with the quantities asked for added up. Product is null when there is none with that ID,
// UnitPrice and LineTotal also when it has no price in the market.
public sealed record OrderQuoteLine(ProductId ProductId, Product? Product, int Quantity, Money? UnitPrice, Money? LineTotal);
