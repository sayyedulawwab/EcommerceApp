using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Ecommerce.IntegrationTests.Migrations;

public sealed class AddProductMarketPricesTests
{
    private const string DatabaseName = "market_prices_migration";

    private readonly IntegrationTestFactory _factory;

    public AddProductMarketPricesTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Migrate_ShouldCopyEachPriceToItsCurrencyColumn_WhenProductsAlreadyExist()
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
        await migrator.MigrateAsync("NormalizeUserEmailCase", cancellationToken);

        // Raw SQL: the current model can't write the old schema.
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO categories (id, name, code, created_on_utc)
            VALUES ('0193a000-0000-7000-8000-000000000001', 'Electronics', 'ELEC', now());

            INSERT INTO products (id, name, description, price_amount, price_currency, quantity, category_id, created_on_utc)
            VALUES ('0193a000-0000-7000-8000-000000000002', 'Bdt product', 'Priced in BDT', 1500.50, 'BDT', 1, '0193a000-0000-7000-8000-000000000001', now()),
                   ('0193a000-0000-7000-8000-000000000003', 'Usd product', 'Priced in USD', 19.99, 'USD', 1, '0193a000-0000-7000-8000-000000000001', now()),
                   ('0193a000-0000-7000-8000-000000000004', 'Zero product', 'Rounded to zero', 0.00, 'BDT', 1, '0193a000-0000-7000-8000-000000000001', now());
            """,
            cancellationToken);

        // Act
        await migrator.MigrateAsync("AddProductMarketPrices", cancellationToken);

        // Assert
        List<string> rows = await db.Database
            .SqlQueryRaw<string>(
                """
                SELECT concat_ws('|', name, coalesce(price_bdt::text, 'null'), coalesce(price_usd::text, 'null'), price_amount, price_currency) AS "Value"
                FROM products
                ORDER BY name
                """)
            .ToListAsync(cancellationToken);

        Assert.Equal(
            ["Bdt product|1500.50|null|1500.50|BDT", "Usd product|null|19.99|19.99|USD", "Zero product|null|null|0.00|BDT"],
            rows);
    }
}
