using FluentValidation;

namespace Ecommerce.Application.Orders.ExpireOrder;

public class ExpireOrderCommandValidator : AbstractValidator<ExpireOrderCommand>
{
    public ExpireOrderCommandValidator()
    {
        RuleFor(c => c.OrderId).NotEmpty();
    }
}
