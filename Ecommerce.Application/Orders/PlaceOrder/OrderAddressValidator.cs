using Ecommerce.Domain.Orders;
using FluentValidation;

namespace Ecommerce.Application.Orders.PlaceOrder;
// None of the messages repeats what was typed: an address is personal data.
internal sealed class OrderAddressValidator : AbstractValidator<OrderAddress>
{
    private const string NulMessage = "'{PropertyName}' can't contain the NUL character.";

    public OrderAddressValidator()
    {
        RuleFor(a => a.FullName).NotEmpty().MaximumLength(Address.FullNameMaxLength).Must(HaveNoNul).WithMessage(NulMessage);
        RuleFor(a => a.Phone).NotEmpty().MaximumLength(Address.PhoneMaxLength).Must(HaveNoNul).WithMessage(NulMessage);
        RuleFor(a => a.Line1).NotEmpty().MaximumLength(Address.LineMaxLength).Must(HaveNoNul).WithMessage(NulMessage);
        RuleFor(a => a.Line2).MaximumLength(Address.LineMaxLength).Must(HaveNoNul).WithMessage(NulMessage);
        RuleFor(a => a.City).NotEmpty().MaximumLength(Address.CityMaxLength).Must(HaveNoNul).WithMessage(NulMessage);
        RuleFor(a => a.PostalCode).MaximumLength(Address.PostalCodeMaxLength).Must(HaveNoNul).WithMessage(NulMessage);
        RuleFor(a => a.Country)
            .Must(Countries.IsKnown)
            .WithMessage("Country must be an ISO 3166-1 alpha-2 code, such as BD");
    }

    // PostgreSQL can't store it in text.
    private static bool HaveNoNul(string? value) => value is null || !value.Contains('\0', StringComparison.Ordinal);
}
