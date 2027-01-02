using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Payments;

// What an admin writes when they close a payment that needed attention.
public record PaymentNote
{
    public const int MaxLength = 500;

    public static readonly Error Invalid = new("PaymentNote.Invalid", "The note is required, can't be longer than 500 characters and can't contain the NUL character", HttpStatusCode.BadRequest);

    private PaymentNote(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<PaymentNote> Create(string? value)
    {
        // PostgreSQL can't store a NUL character in text.
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxLength || value.Contains('\0', StringComparison.Ordinal))
        {
            return Result.Failure<PaymentNote>(Invalid);
        }

        return new PaymentNote(value);
    }
}
