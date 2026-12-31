using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;

namespace Ecommerce.Application.Products.SearchProduct;

// One "name:value" filter of a product search. The first colon separates: a name can't contain one, a value can.
public static class SpecificationFilter
{
    // Both sides follow the rules of a stored specification, so spaces at both ends are removed.
    public static Result<ProductSpecification> Parse(string? text)
    {
        int colon = text?.IndexOf(':', StringComparison.Ordinal) ?? -1;

        return colon < 0
            ? Result.Failure<ProductSpecification>(ProductSpecification.Invalid)
            : ProductSpecification.Create(text![..colon], text[(colon + 1)..]);
    }
}
