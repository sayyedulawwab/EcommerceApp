using Ecommerce.Domain.Payments;
using FluentValidation;

namespace Ecommerce.Application.Payments.RecordPayment;

public class RecordPaymentCommandValidator : AbstractValidator<RecordPaymentCommand>
{
    public RecordPaymentCommandValidator()
    {
        RuleFor(command => command.Reference)
            .NotEmpty()
            .MaximumLength(Payment.ReferenceMaxLength)
            // The database can't hold this character, so it can't be searched for either.
            .Must(reference => reference is null || !reference.Contains('\0', StringComparison.Ordinal))
            .WithMessage("The reference has a character that isn't allowed");
    }
}
