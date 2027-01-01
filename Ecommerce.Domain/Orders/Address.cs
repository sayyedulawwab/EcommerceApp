using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Orders;

// Where an order goes. Personal data: never log it or put it in an error message.
public sealed record Address
{
    public const int FullNameMaxLength = 100;
    public const int PhoneMaxLength = 20;
    public const int LineMaxLength = 200;
    public const int CityMaxLength = 100;
    public const int PostalCodeMaxLength = 20;
    public const int CountryLength = 2;

    public static readonly Error Invalid = new(
        "Address.Invalid",
        "The address is missing a required field, has a field that is too long or contains the NUL character, or has an unknown country code",
        HttpStatusCode.BadRequest);

    private Address(string fullName, string phone, string line1, string? line2, string city, string? postalCode, string country)
    {
        FullName = fullName;
        Phone = phone;
        Line1 = line1;
        Line2 = line2;
        City = city;
        PostalCode = postalCode;
        Country = country;
    }

    public string FullName { get; }
    public string Phone { get; }
    public string Line1 { get; }
    public string? Line2 { get; }
    public string City { get; }
    public string? PostalCode { get; }
    public string Country { get; }

    public static Result<Address> Create(string? fullName, string? phone, string? line1, string? line2, string? city, string? postalCode, string? country)
    {
        if (!IsFilled(fullName, FullNameMaxLength) || !IsFilled(phone, PhoneMaxLength) || !IsFilled(line1, LineMaxLength)
            || !IsFilled(city, CityMaxLength) || !Fits(line2, LineMaxLength) || !Fits(postalCode, PostalCodeMaxLength)
            || !Countries.IsKnown(country))
        {
            return Result.Failure<Address>(Invalid);
        }

        return new Address(fullName!, phone!, line1!, line2, city!, postalCode, country!);
    }

    // A record prints every property, so a log line or an exception message with an address would hold it.
    public override string ToString() => nameof(Address);

    private static bool IsFilled(string? value, int maxLength) => !string.IsNullOrWhiteSpace(value) && Fits(value, maxLength);

    // PostgreSQL can't store a NUL character in text.
    private static bool Fits(string? value, int maxLength) =>
        value is null || (value.Length <= maxLength && !value.Contains('\0', StringComparison.Ordinal));
}
