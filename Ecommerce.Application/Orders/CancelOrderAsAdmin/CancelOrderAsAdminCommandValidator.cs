using FluentValidation;

namespace Ecommerce.Application.Orders.CancelOrderAsAdmin;

public class CancelOrderAsAdminCommandValidator : AbstractValidator<CancelOrderAsAdminCommand>
{
    public CancelOrderAsAdminCommandValidator()
    {
        RuleFor(c => c.OrderId).NotEmpty().OverridePropertyName("Id");
    }
}
