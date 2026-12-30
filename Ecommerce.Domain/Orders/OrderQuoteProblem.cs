using Ecommerce.Domain.Products;

namespace Ecommerce.Domain.Orders;

// ProductId is null for a problem with the coupon.
public sealed record OrderQuoteProblem(OrderQuoteProblemCode Code, ProductId? ProductId);
