using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Orders;

// What cancelling an order changes besides the order, for the customer's cancel, the admin's and an unpaid order's.
internal static class CancellationData
{
    public static async Task<(Dictionary<ProductId, Product> Products, Coupon? Coupon)> LoadAsync(
        IApplicationDbContext dbContext,
        Order order,
        CancellationToken cancellationToken)
    {
        var productIds = order.OrderItems.Select(item => item.ProductId).Distinct().ToList();

        Dictionary<ProductId, Product> products = await dbContext.Products
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);

        Coupon? coupon = order.CouponId is null
            ? null
            : await dbContext.Coupons.FirstAsync(coupon => coupon.Id == order.CouponId, cancellationToken);

        return (products, coupon);
    }
}
