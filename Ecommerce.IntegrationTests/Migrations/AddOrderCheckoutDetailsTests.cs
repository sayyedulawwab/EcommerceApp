using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Shared;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Ecommerce.IntegrationTests.Migrations;

public sealed class AddOrderCheckoutDetailsTests
{
    private const string DatabaseName = "checkout_details_migration";

    private readonly IntegrationTestFactory _factory;

    public AddOrderCheckoutDetailsTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Migrate_ShouldReadOrdersFromBeforeAndFromThePreviousRelease_AsCashWithoutFeeOrAddress()
    {
        // Arrange
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        // A separate database, so the shared one stays at the latest migration for the other tests.
        await using (var connection = new NpgsqlConnection(_factory.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken);
            await using var create = new NpgsqlCommand($"CREATE DATABASE {DatabaseName}", connection);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        await using AsyncServiceScope scope = _factory.Services.CreateAsyncScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.SetConnectionString(new NpgsqlConnectionStringBuilder(_factory.ConnectionString) { Database = DatabaseName }.ConnectionString);

        IMigrator migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("AddProductImages", cancellationToken);

        // Raw SQL: the current model can't write the old schema.
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO users (id, first_name, last_name, email, password_hash, is_admin)
            VALUES ('0193a000-0000-7000-8000-000000000001', 'Jane', 'Doe', 'jane@example.com', 'x', false);

            INSERT INTO orders (id, user_id, status, total_price_amount, total_price_currency, discount_amount, discount_currency, created_on_utc)
            VALUES ('0193a000-0000-7000-8000-000000000002', '0193a000-0000-7000-8000-000000000001', 1, 1500, 'BDT', 0, 'BDT', now()),
                   ('0193a000-0000-7000-8000-000000000003', '0193a000-0000-7000-8000-000000000001', 1, 20, 'USD', 0, 'USD', now());
            """,
            cancellationToken);

        // Act
        await migrator.MigrateAsync(targetMigration: null, cancellationToken);

        // The previous release keeps inserting while the new one is deployed, and after a rollback.
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO orders (id, user_id, status, total_price_amount, total_price_currency, discount_amount, discount_currency, created_on_utc)
            VALUES ('0193a000-0000-7000-8000-000000000004', '0193a000-0000-7000-8000-000000000001', 1, 30, 'USD', 0, 'USD', now());
            """,
            cancellationToken);

        // Assert
        List<Order> orders = await db.Orders.AsNoTracking().ToListAsync(cancellationToken);
        orders = [.. orders.OrderBy(order => order.Id.Value)];

        Assert.Equal([Market.Bangladesh, Market.International, Market.International], orders.Select(order => order.PlacedIn));
        Assert.Equal([Market.Bangladesh, Market.International, null], orders.Select(order => order.Market));
        Assert.All(orders, order =>
        {
            Assert.Equal(PaymentMethod.CashOnDelivery, order.PaymentMethod);
            Assert.Equal(0m, order.DeliveryFee);
            Assert.Null(order.ShippingAddress);
        });
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
