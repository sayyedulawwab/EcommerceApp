using Ecommerce.Domain.Shop;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Ecommerce.IntegrationTests.Migrations;

public sealed class AddShopContentTests
{
    private const string DatabaseName = "shop_content_migration";

    private readonly IntegrationTestFactory _factory;

    public AddShopContentTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Migrate_ShouldAddTheSampleContent_WhenTheDatabaseIsNew()
    {
        // Arrange
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        // A separate database: the shared one has its row put back by the reset, not by the migration.
        await using (var connection = new NpgsqlConnection(_factory.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken);
            await using var create = new NpgsqlCommand($"CREATE DATABASE {DatabaseName}", connection);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        await using AsyncServiceScope scope = _factory.Services.CreateAsyncScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.SetConnectionString(new NpgsqlConnectionStringBuilder(_factory.ConnectionString) { Database = DatabaseName }.ConnectionString);

        // Act
        await db.Database.MigrateAsync(cancellationToken);

        // Assert
        ShopContent content = await db.ShopContent.AsNoTracking().SingleAsync(cancellationToken);

        Assert.Equal(ShopContentId.Only, content.Id);
        Assert.Equal("Bondor", content.Name.Value);
        Assert.NotEmpty(content.ReturnsPage.Value);
    }
}
