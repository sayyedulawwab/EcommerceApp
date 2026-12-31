using Ecommerce.Domain.Orders;
using FluentValidation;

namespace Ecommerce.Application.Orders.PlaceOrder;
// None of the messages repeats what was typed: an address is personal data.
internal sealed class OrderAddressValidator : AbstractValidator<OrderAddress>
{
    public OrderAddressValidator()
    {
        RuleFor(a => a.FullName).NotEmpty().MaximumLength(Address.FullNameMaxLength);
        RuleFor(a => a.Phone).NotEmpty().MaximumLength(Address.PhoneMaxLength);
        RuleFor(a => a.Line1).NotEmpty().MaximumLength(Address.LineMaxLength);
        RuleFor(a => a.Line2).MaximumLength(Address.LineMaxLength);
        RuleFor(a => a.City).NotEmpty().MaximumLength(Address.CityMaxLength);
        RuleFor(a => a.PostalCode).MaximumLength(Address.PostalCodeMaxLength);
        RuleFor(a => a.Country)
            .Must(Countries.IsKnown)
            .WithMessage("Country must be an ISO 3166-1 alpha-2 code, such as BD");
    }
}
