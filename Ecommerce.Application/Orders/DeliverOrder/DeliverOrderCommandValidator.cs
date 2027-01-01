using FluentValidation;

namespace Ecommerce.Application.Orders.DeliverOrder;

public class DeliverOrderCommandValidator : AbstractValidator<DeliverOrderCommand>
{
    public DeliverOrderCommandValidator()
    {
        RuleFor(c => c.OrderId).NotEmpty().OverridePropertyName("Id");
    }
}
