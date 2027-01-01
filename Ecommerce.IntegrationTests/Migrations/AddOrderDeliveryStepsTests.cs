using Ecommerce.Domain.Orders;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Ecommerce.IntegrationTests.Migrations;

public sealed class AddOrderDeliveryStepsTests
{
    private const string Before = "AddOrderClientOrderId";

    private readonly IntegrationTestFactory _factory;

    public AddOrderDeliveryStepsTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Migrate_ShouldStopAndChangeNothing_WhenAnOrderHasARemovedStatus(int status)
    {
        // Arrange
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using AsyncServiceScope scope = _factory.Services.CreateAsyncScope();
        ApplicationDbContext db = await CreateDatabaseAsync(scope, $"delivery_steps_migration_{status}", status);

        // Act
        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
            () => db.GetService<IMigrator>().MigrateAsync(targetMigration: null, cancellationToken));

        // Assert
        Assert.Contains("status 2 or 3", exception.MessageText, StringComparison.Ordinal);
        Assert.Equal(Before, (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Last()[15..]);
        Assert.Equal(0, await PaidColumnsAsync(db, cancellationToken));
    }

    [Fact]
    public async Task Migrate_ShouldKeepEveryOtherOrder_AndGoBack()
    {
        // Arrange
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using AsyncServiceScope scope = _factory.Services.CreateAsyncScope();
        ApplicationDbContext db = await CreateDatabaseAsync(scope, "delivery_steps_migration", status: 1);
        IMigrator migrator = db.GetService<IMigrator>();

        // Act
        await migrator.MigrateAsync(targetMigration: null, cancellationToken);
        Order order = await db.Orders.AsNoTracking().SingleAsync(cancellationToken);
        await migrator.MigrateAsync(Before, cancellationToken);

        // Assert
        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Null(order.PaidOnUtc);
        Assert.Null(order.PackedOnUtc);
        Assert.Equal(0, await PaidColumnsAsync(db, cancellationToken));
    }

    // A database of its own at the migration before, with one order in the status. The shared one stays at the
    // latest migration for the other tests.
    private async Task<ApplicationDbContext> CreateDatabaseAsync(AsyncServiceScope scope, string name, int status)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        await using (var connection = new NpgsqlConnection(_factory.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken);
#pragma warning disable CA2100 // The name comes from this class, and CREATE DATABASE takes no parameter.
            await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", connection);
#pragma warning restore CA2100
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.SetConnectionString(new NpgsqlConnectionStringBuilder(_factory.ConnectionString) { Database = name }.ConnectionString);

        await db.GetService<IMigrator>().MigrateAsync(Before, cancellationToken);

        // Raw SQL: the current model can't write the old schema.
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO users (id, first_name, last_name, email, password_hash, is_admin)
            VALUES ('0193a000-0000-7000-8000-000000000001', 'Jane', 'Doe', 'jane@example.com', 'x', false);

            INSERT INTO orders (id, user_id, status, total_price_amount, total_price_currency, discount_amount, discount_currency, created_on_utc)
            VALUES ('0193a000-0000-7000-8000-000000000002', '0193a000-0000-7000-8000-000000000001', {status}, 1500, 'BDT', 0, 'BDT', now());
            """,
            cancellationToken);

        return db;
    }

    private static Task<int> PaidColumnsAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        return db.Database
            .SqlQueryRaw<int>("""SELECT count(*)::int AS "Value" FROM information_schema.columns WHERE table_name = 'orders' AND column_name = 'paid_on_utc'""")
            .SingleAsync(cancellationToken);
    }
}
