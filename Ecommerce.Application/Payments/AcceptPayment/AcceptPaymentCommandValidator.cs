using FluentValidation;

namespace Ecommerce.Application.Payments.AcceptPayment;

public class AcceptPaymentCommandValidator : AbstractValidator<AcceptPaymentCommand>
{
    public AcceptPaymentCommandValidator()
    {
        RuleFor(c => c.PaymentId).NotEmpty().OverridePropertyName("Id");
        RuleFor(c => c.Note).ValidPaymentNote();
    }
}
