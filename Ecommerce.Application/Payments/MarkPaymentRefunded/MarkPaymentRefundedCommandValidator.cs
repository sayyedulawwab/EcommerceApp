using FluentValidation;

namespace Ecommerce.Application.Payments.MarkPaymentRefunded;

public class MarkPaymentRefundedCommandValidator : AbstractValidator<MarkPaymentRefundedCommand>
{
    public MarkPaymentRefundedCommandValidator()
    {
        RuleFor(c => c.PaymentId).NotEmpty().OverridePropertyName("Id");
        RuleFor(c => c.Note).ValidPaymentNote();
    }
}
