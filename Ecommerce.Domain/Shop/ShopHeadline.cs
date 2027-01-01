using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Shop;

public record ShopHeadline
{
    public const int MaxLength = 120;

    public static readonly Error Invalid = new("ShopHeadline.Invalid", "The headline is required, can't be longer than 120 characters and can't contain the NUL character", HttpStatusCode.BadRequest);

    private ShopHeadline(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<ShopHeadline> Create(string? value)
    {
        // PostgreSQL can't store a NUL character in text.
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxLength || value.Contains('\0', StringComparison.Ordinal))
        {
            return Result.Failure<ShopHeadline>(Invalid);
        }

        return new ShopHeadline(value);
    }
}
