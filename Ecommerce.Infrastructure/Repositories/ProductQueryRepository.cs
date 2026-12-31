using System.Data;
using System.Globalization;
using System.Text;
using Dapper;
using Ecommerce.Application.Products;
using Ecommerce.Application.Products.SearchProduct;
using Ecommerce.Domain.Shared;
using Npgsql;

namespace Ecommerce.Infrastructure.Repositories;

internal sealed class ProductQueryRepository(NpgsqlDataSource dataSource) : IProductQueryRepository
{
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
        CommandDefinition command = new(sql, new
        {
            query.CategoryId,
            query.MinPrice,
            query.MaxPrice,
            Keyword = EscapeLikePattern(query.Keyword),
            Page = page,
            PageSize = pageSize
        }, cancellationToken: cancellationToken);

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
