using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Exceptions;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Reviews;
using Ecommerce.Domain.Shop;
using Ecommerce.Domain.Users;
using Ecommerce.Infrastructure.DomainEvents;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Data;

namespace Ecommerce.Infrastructure;
public sealed class ApplicationDbContext(DbContextOptions options, IDomainEventsDispatcher domainEventsDispatcher)
    : DbContext(options), IApplicationDbContext
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ShopContent> ShopContent => Set<ShopContent>();
    public DbSet<ShopImage> ShopImages => Set<ShopImage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Needed by the trigram index on products.name.
        modelBuilder.HasPostgresExtension("pg_trgm");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            int result = await base.SaveChangesAsync(cancellationToken);

            await PublishDomainEventsAsync();

            return result;
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyException("Concurrency exception occurred.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgresException)
        {
            throw new UniqueConstraintException("A unique constraint was violated.", ex, postgresException.ConstraintName);
        }
    }

    private async Task PublishDomainEventsAsync()
    {
        // Pulling empties each aggregate's list, so a second SaveChangesAsync can't publish the same event twice.
        List<IDomainEvent> domainEvents =
        [
            .. ChangeTracker
                .Entries<IHasDomainEvents>()
                .SelectMany(entry => entry.Entity.PullDomainEvents()),
        ];

        await domainEventsDispatcher.DispatchAsync(domainEvents);
    }
}
