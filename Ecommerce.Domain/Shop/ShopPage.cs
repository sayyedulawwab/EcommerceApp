using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Shop;

// A page in Markdown, kept exactly as typed: the API makes no HTML of it. May be empty.
public record ShopPage
{
    public const int MaxLength = 10_000;

    public static readonly Error Invalid = new("ShopPage.Invalid", "A page can't be longer than 10,000 characters or contain the NUL character", HttpStatusCode.BadRequest);

    private ShopPage(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<ShopPage> Create(string? value)
    {
        // PostgreSQL can't store a NUL character in text.
        if (value is null || value.Length > MaxLength || value.Contains('\0', StringComparison.Ordinal))
        {
            return Result.Failure<ShopPage>(Invalid);
        }

        return new ShopPage(value);
    }
}
