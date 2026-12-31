using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Products.GetProductFilters;

// CategoryId is nullable so a request without it gets a validation error. Without a market every product counts.
public record GetProductFiltersQuery(Guid? CategoryId, string? Market) : IQuery<IReadOnlyList<ProductFilterResponse>>;
