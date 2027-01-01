using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Users;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Helpers;

// A customer's new cash order: 3 of a keyboard with 10 in stock, with a coupon of 10 percent.
internal sealed record PlacedOrder(Guid Id, User Customer, Product Keyboard)
{
    public static async Task<PlacedOrder> CreateAsync(IntegrationTestFactory factory)
    {
        await factory.ResetDatabaseAsync();

        User customer = UserData.Create();
        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, "BDT");
        Coupon coupon = CouponData.Create(maxRedemptions: 5);

        await factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.AddRange(customer, category, keyboard, coupon);
            await db.SaveChangesAsync();
        });

        using HttpClient client = factory.CreateClientForUser(customer.Id.Value);
        Guid id = await OrderData.PlaceAsync(client, keyboard, 3, "SAVE10");

        return new PlacedOrder(id, customer, keyboard);
    }

    public Task<Order> LoadAsync(IntegrationTestFactory factory)
    {
        var id = new OrderId(Id);

        return factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Order>().AsNoTracking().SingleAsync(order => order.Id == id));
    }

    public Task<List<Payment>> PaymentsAsync(IntegrationTestFactory factory)
    {
        var id = new OrderId(Id);

        return factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Payment>().AsNoTracking().Where(payment => payment.OrderId == id).ToListAsync());
    }

    public Task<int> StockAsync(IntegrationTestFactory factory)
    {
        return factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().Where(p => p.Id == Keyboard.Id).Select(p => p.Quantity).SingleAsync());
    }

    public static Task<int> CouponUsesAsync(IntegrationTestFactory factory)
    {
        return factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Coupon>().Select(c => c.RedemptionCount).SingleAsync());
    }

    // For states no operation of this release leads to.
    public static Task UpdateAsync(IntegrationTestFactory factory, string sql)
    {
        return factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlRawAsync(sql));
    }
}
