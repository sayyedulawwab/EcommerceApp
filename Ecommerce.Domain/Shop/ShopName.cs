using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Shop;

public record ShopName
{
    public const int MaxLength = 60;

    public static readonly Error Invalid = new("ShopName.Invalid", "The shop's name is required, can't be longer than 60 characters and can't contain the NUL character", HttpStatusCode.BadRequest);

    private ShopName(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<ShopName> Create(string? value)
    {
        // PostgreSQL can't store a NUL character in text.
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxLength || value.Contains('\0', StringComparison.Ordinal))
        {
            return Result.Failure<ShopName>(Invalid);
        }

        return new ShopName(value);
    }
}
