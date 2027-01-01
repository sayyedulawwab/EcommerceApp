using FluentValidation;

namespace Ecommerce.Application.Orders.PackOrder;

public class PackOrderCommandValidator : AbstractValidator<PackOrderCommand>
{
    public PackOrderCommandValidator()
    {
        RuleFor(c => c.OrderId).NotEmpty().OverridePropertyName("Id");
    }
}
