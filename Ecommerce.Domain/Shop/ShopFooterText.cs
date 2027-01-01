using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Shop;

// May be empty.
public record ShopFooterText
{
    public const int MaxLength = 300;

    public static readonly Error Invalid = new("ShopFooterText.Invalid", "The footer text can't be longer than 300 characters or contain the NUL character", HttpStatusCode.BadRequest);

    private ShopFooterText(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<ShopFooterText> Create(string? value)
    {
        // PostgreSQL can't store a NUL character in text.
        if (value is null || value.Length > MaxLength || value.Contains('\0', StringComparison.Ordinal))
        {
            return Result.Failure<ShopFooterText>(Invalid);
        }

        return new ShopFooterText(value);
    }
}
