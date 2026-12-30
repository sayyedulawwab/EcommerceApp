using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Products;

// One fact about a product, such as Capacity: 1.7 L. The values are text. The rules for a product's whole list are in Product.
public record ProductSpecification
{
    public const int MaxNameLength = 40;
    public const int MaxValueLength = 100;

    public static readonly Error Invalid = new(
        "ProductSpecification.Invalid",
        "A specification needs a name of at most 40 characters without a colon, and a value of at most 100 characters",
        HttpStatusCode.BadRequest);

    private ProductSpecification(string name, string value)
    {
        Name = name;
        Value = value;
    }

    public string Name { get; }
    public string Value { get; }

    // Spaces at both ends are removed first, so they don't count towards the length.
    public static Result<ProductSpecification> Create(string? name, string? value)
    {
        string trimmedName = name?.Trim() ?? string.Empty;
        string trimmedValue = value?.Trim() ?? string.Empty;

        // A colon is left out of names so that "name:value" can be split at the first colon.
        if (!IsValidText(trimmedName, MaxNameLength) || trimmedName.Contains(':', StringComparison.Ordinal) || !IsValidText(trimmedValue, MaxValueLength))
        {
            return Result.Failure<ProductSpecification>(Invalid);
        }

        return new ProductSpecification(trimmedName, trimmedValue);
    }

    // PostgreSQL can't store the NUL character in jsonb.
    private static bool IsValidText(string text, int maxLength) =>
        text.Length > 0 && text.Length <= maxLength && !text.Contains('\0', StringComparison.Ordinal);
}
