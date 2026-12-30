using System.Data;
using System.Globalization;
using System.Text;
using Dapper;
using Ecommerce.Application.Products;
using Ecommerce.Application.Products.GetProductFilters;
using Ecommerce.Application.Products.SearchProduct;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Infrastructure.Configurations;
using Npgsql;

namespace Ecommerce.Infrastructure.Repositories;

internal sealed class ProductQueryRepository(NpgsqlDataSource dataSource) : IProductQueryRepository
{
    // The filters of a category: the most used names, and the most used values of each.
    private const int MaxFilterNames = 8;
    private const int MaxFilterValues = 20;

    // Column names cannot be parameters, so a market's price column comes from this fixed list, never from the request.
    private static readonly Dictionary<string, string> PriceColumns = new(StringComparer.Ordinal)
    {
        [Market.Bangladesh.Name] = "p.price_bdt",
        [Market.International.Name] = "p.price_usd"
    };

    public async Task<ProductSearchResult> SearchAsync(
        SearchProductQuery query,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        // A pooled connection, opened asynchronously; disposing it returns it to the pool.
        await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken);

        // List to hold SQL conditions
        var conditions = new List<string>();

        // Dynamic filtering conditions
        if (query.CategoryId.HasValue)
        {
            conditions.Add("p.category_id = @CategoryId");
        }
        // Null without a market: then every product is listed, and the validator refuses a price filter or sort.
        string? priceColumn = query.Market is null ? null : PriceColumns[query.Market];

        if (priceColumn is not null)
        {
            // A product isn't sold in a market it has no price for.
            conditions.Add($"{priceColumn} IS NOT NULL");

            if (query.MinPrice.HasValue)
            {
                conditions.Add($"{priceColumn} >= @MinPrice");
            }
            if (query.MaxPrice.HasValue)
            {
                conditions.Add($"{priceColumn} <= @MaxPrice");
            }
        }
        // Whitespace counts as no keyword, as in the handler, so it can't be cached under the no-keyword key with a filter applied.
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            // The keyword is text to find, not a pattern: % and _ are escaped in the parameter below.
            conditions.Add("p.name ILIKE '%' || @Keyword || '%' ESCAPE '\\'");
        }

        var parameters = new DynamicParameters(new
        {
            query.CategoryId,
            query.MinPrice,
            query.MaxPrice,
            Keyword = EscapeLikePattern(query.Keyword),
            Page = page,
            PageSize = pageSize
        });

        AddSpecificationFilters(query.Spec, conditions, parameters);

        // The page query and the count query share this WHERE clause, so the total always matches the filters.
        string where = conditions.Count > 0 ? " WHERE " + string.Join(" AND ", conditions) : string.Empty;

        // Handle sorting
        // Column names cannot be parameters, so only these values are ever appended to the SQL.
        string[] allowedSortColumns = ["Name", "PriceAmount", "CreatedOnUtc"];
        string sortColumn = query.SortColumn is { } column && allowedSortColumns.Contains(column) ? column : "CreatedOnUtc"; // Default to CreatedOnUtc if invalid
        string sortOrder = string.Equals(query.SortOrder, "desc", StringComparison.OrdinalIgnoreCase) ? "DESC" : "ASC"; // Default to ASC if invalid

        // Two statements in one round trip: the page of rows, then the number of rows that match the whole search.
        var sqlBuilder = new StringBuilder(@"
        SELECT
            p.id AS Id,
            p.name AS Name,
            p.description AS Description,
            p.price_bdt AS PriceBdt,
            p.price_usd AS PriceUsd,
            p.quantity AS Quantity,
            p.created_on_utc AS CreatedOnUtc,
            p.updated_on_utc AS UpdatedOnUtc,
            p.category_id AS CategoryId
        FROM products AS p");

        sqlBuilder.Append(where);

        // "PriceAmount" is the name clients send; the column is the market's price, as in the price filter above.
        string orderColumn = sortColumn == "PriceAmount" && priceColumn is not null ? priceColumn : sortColumn;

        // The ID is the last sort key, so rows with equal values keep one order and a page never repeats or skips a row.
        sqlBuilder.AppendFormat(CultureInfo.InvariantCulture, " ORDER BY {0} {1}, p.id", orderColumn, sortOrder);

        sqlBuilder.Append(" OFFSET (@PageSize * (@Page - 1)) ROWS FETCH NEXT @PageSize ROWS ONLY;");

        sqlBuilder.Append(" SELECT COUNT(*) FROM products AS p").Append(where).Append(';');

        string sql = sqlBuilder.ToString();

        // Execute query with parameters
        CommandDefinition command = new(sql, parameters, cancellationToken: cancellationToken);

        List<ProductResponse> products;
        long totalCount;

        await using (SqlMapper.GridReader grid = await connection.QueryMultipleAsync(command))
        {
            products = [.. await grid.ReadAsync<ProductResponse>()];
            totalCount = await grid.ReadSingleAsync<long>();
        }

        await AddImagesAsync(connection, products, cancellationToken);

        return new ProductSearchResult(products, totalCount);
    }

    public async Task<List<ProductFilterResponse>> GetFiltersAsync(
        Guid categoryId,
        string? market,
        CancellationToken cancellationToken = default)
    {
        await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken);

        // A product has each name at most once, so the rows of a value are its products, and the rows of a name
        // are the products that have it. Equal counts are ordered by the "C" collation (code point order), which
        // is the same on every server.
        var sqlBuilder = new StringBuilder("""
            WITH counted AS (
                SELECT s.item ->> 'name' AS name, s.item ->> 'value' AS value, COUNT(*) AS products
                FROM products AS p
                CROSS JOIN LATERAL jsonb_array_elements(p.specifications) AS s(item)
                WHERE p.category_id = @CategoryId
            """);

        // As in the search: a product isn't sold in a market it has no price for.
        if (market is not null)
        {
            sqlBuilder.Append(" AND ").Append(PriceColumns[market]).Append(" IS NOT NULL");
        }

        sqlBuilder.Append('\n').Append("""
                GROUP BY 1, 2
            ),
            totalled AS (
                SELECT name, value, products,
                    SUM(products) OVER (PARTITION BY name) AS name_products,
                    ROW_NUMBER() OVER (PARTITION BY name ORDER BY products DESC, value COLLATE "C") AS value_rank
                FROM counted
            ),
            ranked AS (
                SELECT name, value, products, value_rank,
                    DENSE_RANK() OVER (ORDER BY name_products DESC, name COLLATE "C") AS name_rank
                FROM totalled
            )
            SELECT name AS Name, value AS Value, products AS Count
            FROM ranked
            WHERE name_rank <= @MaxNames AND value_rank <= @MaxValues
            ORDER BY name_rank, value_rank;
            """);

        CommandDefinition command = new(
            sqlBuilder.ToString(),
            new { CategoryId = categoryId, MaxNames = MaxFilterNames, MaxValues = MaxFilterValues },
            cancellationToken: cancellationToken);

        IEnumerable<(string Name, string Value, long Count)> rows = await connection.QueryAsync<(string Name, string Value, long Count)>(command);

        // GroupBy keeps the order of the rows, both of the names and of the values inside one.
        return [.. rows
            .GroupBy(row => row.Name, StringComparer.Ordinal)
            .Select(group => new ProductFilterResponse
            {
                Name = group.Key,
                Values = [.. group.Select(row => new ProductFilterValueResponse { Value = row.Value, Count = row.Count })]
            })];
    }

    // Values of one name are alternatives, and every name must match. Each value is a containment test (@>),
    // which the GIN index on specifications can serve, with its JSON sent as a parameter.
    private static void AddSpecificationFilters(List<string>? filters, List<string> conditions, DynamicParameters parameters)
    {
        IEnumerable<IGrouping<string, ProductSpecification>> byName = (filters ?? [])
            .Select(text => SpecificationFilter.Parse(text).Value)
            .Distinct()
            .GroupBy(specification => specification.Name, StringComparer.Ordinal);

        int count = 0;

        foreach (IGrouping<string, ProductSpecification> values in byName)
        {
            List<string> alternatives = [];

            foreach (ProductSpecification specification in values)
            {
                string parameter = string.Create(CultureInfo.InvariantCulture, $"Spec{count++}");

                parameters.Add(parameter, ProductConfiguration.ToJson([specification]));
                alternatives.Add($"p.specifications @> @{parameter}::jsonb");
            }

            conditions.Add($"({string.Join(" OR ", alternatives)})");
        }
    }

    // The pictures of the whole page in one query, not one per product.
    private static async Task AddImagesAsync(NpgsqlConnection connection, List<ProductResponse> products, CancellationToken cancellationToken)
    {
        if (products.Count == 0)
        {
            return;
        }

        CommandDefinition command = new(
            "SELECT product_id AS ProductId, id AS Id FROM product_images WHERE product_id = ANY(@ProductIds) ORDER BY product_id, position;",
            new { ProductIds = products.Select(product => product.Id).ToArray() },
            cancellationToken: cancellationToken);

        ILookup<Guid, Guid> images = (await connection.QueryAsync<(Guid ProductId, Guid Id)>(command))
            .ToLookup(row => row.ProductId, row => row.Id);

        foreach (ProductResponse product in products)
        {
            product.Images.AddRange(images[product.Id].Select(id => new ProductImageResponse { Id = id }));
        }
    }

    // ILIKE treats % and _ as wildcards and \ as the escape character, so each one gets a \ in front of it.
    private static string? EscapeLikePattern(string? value) =>
        value?.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}
