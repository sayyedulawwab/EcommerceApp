using FluentValidation;

namespace Ecommerce.Application.Orders.ShipOrder;

public class ShipOrderCommandValidator : AbstractValidator<ShipOrderCommand>
{
    public ShipOrderCommandValidator()
    {
        RuleFor(c => c.OrderId).NotEmpty().OverridePropertyName("Id");
    }
}
