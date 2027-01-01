using FluentValidation;

namespace Ecommerce.Application.Payments.StartPayment;

public class StartPaymentCommandValidator : AbstractValidator<StartPaymentCommand>
{
    public StartPaymentCommandValidator()
    {
        RuleFor(c => c.UserId).NotEmpty();
        RuleFor(c => c.OrderId).NotEmpty().OverridePropertyName("Id");
    }
}
