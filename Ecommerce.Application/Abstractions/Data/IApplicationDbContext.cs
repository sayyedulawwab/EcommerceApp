using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Reviews;
using Ecommerce.Domain.Shop;
using Ecommerce.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Abstractions.Data;

// Command handlers load and save aggregates through the DbContext directly.
// Reads that need hand-written SQL go through a query repository instead (IProductQueryRepository).
public interface IApplicationDbContext
{
    DbSet<Category> Categories { get; }
    DbSet<Coupon> Coupons { get; }
    DbSet<Product> Products { get; }
    DbSet<ProductImage> ProductImages { get; }
    DbSet<Order> Orders { get; }
    DbSet<Payment> Payments { get; }
    DbSet<Review> Reviews { get; }
    DbSet<User> Users { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<ShopContent> ShopContent { get; }
    DbSet<ShopImage> ShopImages { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
