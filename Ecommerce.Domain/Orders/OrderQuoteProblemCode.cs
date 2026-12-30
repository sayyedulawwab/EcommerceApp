namespace Ecommerce.Domain.Orders;

public enum OrderQuoteProblemCode
{
    NotFound = 1,
    NotSoldInMarket = 2,
    InsufficientStock = 3,
    CouponInvalid = 4,
}
