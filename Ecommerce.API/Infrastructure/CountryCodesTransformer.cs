using System.Text.Json.Nodes;
using Ecommerce.API.Controllers.Orders;
using Ecommerce.Domain.Orders;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Ecommerce.API.Infrastructure;

/// <summary>
/// Lists the country codes an order address takes, so a client that keeps its own list of countries
/// finds a difference when it generates its types. The validator is what enforces the list.
/// </summary>
internal sealed class CountryCodesTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.JsonTypeInfo.Type == typeof(PlaceOrderAddressRequest)
            && schema.Properties is not null
            && schema.Properties.TryGetValue("country", out IOpenApiSchema? property)
            && property is OpenApiSchema country)
        {
            country.Enum = [.. Countries.All.Order(StringComparer.Ordinal).Select(code => (JsonNode)code)];
        }

        return Task.CompletedTask;
    }
}
