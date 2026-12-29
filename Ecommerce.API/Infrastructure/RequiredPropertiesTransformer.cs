using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Ecommerce.API.Infrastructure;

/// <summary>
/// Marks every property that can't be null in C# as required in the OpenAPI document. By default only
/// "required" and constructor members are, so a client would see values the API always sends as optional.
/// </summary>
internal sealed class RequiredPropertiesTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (schema.Properties is null)
        {
            return Task.CompletedTask;
        }

        foreach (string name in context.JsonTypeInfo.Properties.Where(property => !property.IsGetNullable).Select(property => property.Name))
        {
            if (!schema.Properties.TryGetValue(name, out IOpenApiSchema? property))
            {
                continue;
            }

            schema.Required ??= new HashSet<string>();
            schema.Required.Add(name);

            // The generator describes a property without a setter as nullable, whatever its type says.
            if (property is OpenApiSchema { Type: { } type } propertySchema)
            {
                propertySchema.Type = type & ~JsonSchemaType.Null;
            }
        }

        return Task.CompletedTask;
    }
}
