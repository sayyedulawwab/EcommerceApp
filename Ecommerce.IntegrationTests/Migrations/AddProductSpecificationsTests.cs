using Ecommerce.Domain.Products;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Ecommerce.IntegrationTests.Migrations;

public sealed class AddProductSpecificationsTests
{
    private const string DatabaseName = "specifications_migration";

    private readonly IntegrationTestFactory _factory;

    public AddProductSpecificationsTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Migrate_ShouldGiveAnEmptyList_WhenAProductIsInsertedWithoutSpecifications()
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
        await migrator.MigrateAsync("AddProductMarketPrices", cancellationToken);

        // Raw SQL: the current model can't write the old schema.
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO categories (id, name, code, created_on_utc)
            VALUES ('0193a000-0000-7000-8000-000000000001', 'Electronics', 'ELEC', now());

            INSERT INTO products (id, name, description, price_bdt, quantity, category_id, created_on_utc)
            VALUES ('0193a000-0000-7000-8000-000000000002', 'Before', 'Added before the migration', 1500, 1, '0193a000-0000-7000-8000-000000000001', now());
            """,
            cancellationToken);

        // Act
        await migrator.MigrateAsync(targetMigration: null, cancellationToken);

        // The previous release keeps inserting while the new one is deployed.
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO products (id, name, description, price_bdt, quantity, category_id, created_on_utc)
            VALUES ('0193a000-0000-7000-8000-000000000003', 'After', 'Added after the migration', 1500, 1, '0193a000-0000-7000-8000-000000000001', now());
            """,
            cancellationToken);

        // Assert
        List<Product> products = await db.Products.AsNoTracking().ToListAsync(cancellationToken);

        Assert.Equal(2, products.Count);
        Assert.All(products, product => Assert.Empty(product.Specifications));

        string index = await db.Database
            .SqlQueryRaw<string>("SELECT indexdef AS \"Value\" FROM pg_indexes WHERE indexname = 'ix_products_specifications'")
            .SingleAsync(cancellationToken);

        Assert.Contains("USING gin (specifications jsonb_path_ops)", index, StringComparison.Ordinal);
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
