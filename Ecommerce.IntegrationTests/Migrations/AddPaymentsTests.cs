using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Shared;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Ecommerce.IntegrationTests.Migrations;

public sealed class AddPaymentsTests
{
    private const string DatabaseName = "payments_migration";

    private readonly IntegrationTestFactory _factory;

    public AddPaymentsTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Migrate_ShouldRecordTheCashOfOrdersDeliveredBefore_AndOfNoOtherOrder()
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
        await migrator.MigrateAsync("AddOrderDeliverySteps", cancellationToken);

        // Raw SQL: the current model can't write the old schema. A delivered cash order, a delivered online order,
        // a placed cash order, and a cash order delivered before that time was kept.
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO users (id, first_name, last_name, email, password_hash, is_admin)
            VALUES ('0193a000-0000-7000-8000-000000000001', 'Jane', 'Doe', 'jane@example.com', 'x', false);

            INSERT INTO orders (id, user_id, status, payment_method, total_price_amount, total_price_currency, discount_amount, discount_currency, created_on_utc, delivered_on_utc, paid_on_utc)
            VALUES ('0193a000-0000-7000-8000-000000000002', '0193a000-0000-7000-8000-000000000001', 4, 1, 1500, 'BDT', 0, 'BDT', '2026-01-01Z', '2026-01-05Z', NULL),
                   ('0193a000-0000-7000-8000-000000000003', '0193a000-0000-7000-8000-000000000001', 4, 2, 20, 'USD', 0, 'USD', '2026-01-01Z', '2026-01-05Z', '2026-01-02Z'),
                   ('0193a000-0000-7000-8000-000000000004', '0193a000-0000-7000-8000-000000000001', 1, 1, 30, 'USD', 0, 'USD', '2026-01-01Z', NULL, NULL),
                   ('0193a000-0000-7000-8000-000000000005', '0193a000-0000-7000-8000-000000000001', 4, 1, 900, 'BDT', 0, 'BDT', '2026-01-03Z', NULL, NULL);
            """,
            cancellationToken);

        // Act
        await migrator.MigrateAsync(targetMigration: null, cancellationToken);

        // Assert
        List<Payment> payments = await db.Payments.AsNoTracking().OrderByDescending(payment => payment.CreatedOnUtc).ToListAsync(cancellationToken);
        Assert.Equal(2, payments.Count);
        Assert.Equal(Guid.Parse("0193a000-0000-7000-8000-000000000005"), payments[1].OrderId.Value);
        Assert.Equal(new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc), payments[1].CreatedOnUtc);

        Payment payment = payments[0];
        Assert.Equal(Guid.Parse("0193a000-0000-7000-8000-000000000002"), payment.OrderId.Value);
        Assert.Equal(PaymentMethod.CashOnDelivery, payment.Method);
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(new Money(1500m, Currency.Bdt), payment.Amount);
        Assert.Equal(new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc), payment.CreatedOnUtc);

        List<Order> orders = await db.Orders.AsNoTracking().ToListAsync(cancellationToken);
        orders = [.. orders.OrderBy(order => order.Id.Value)];
        Assert.Equal(
            [new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), null, new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc)],
            orders.Select(order => order.PaidOnUtc));
        Assert.False(db.Database.HasPendingModelChanges());

        // The migration can be undone.
        await migrator.MigrateAsync("AddOrderDeliverySteps", cancellationToken);
        Assert.DoesNotContain(
            await db.Database.GetAppliedMigrationsAsync(cancellationToken),
            migration => migration.EndsWith("AddPayments", StringComparison.Ordinal));
    }
}
