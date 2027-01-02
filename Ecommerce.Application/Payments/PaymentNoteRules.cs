using Ecommerce.Domain.Payments;
using FluentValidation;

namespace Ecommerce.Application.Payments;

// The rules for the note an admin closes a payment with, shared by both ways to close one.
internal static class PaymentNoteRules
{
    public static void ValidPaymentNote<T>(this IRuleBuilderInitial<T, string> rule)
    {
        rule.NotEmpty()
            .MaximumLength(PaymentNote.MaxLength)
            // PostgreSQL can't store it in text.
            .Must(note => note is null || !note.Contains('\0', StringComparison.Ordinal))
            .WithMessage("'{PropertyName}' can't contain the NUL character.");
    }
}
