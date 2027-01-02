using Ecommerce.Application.Payments.AcceptPayment;
using Ecommerce.Application.Payments.MarkPaymentRefunded;
using FluentValidation.Results;

namespace Ecommerce.Application.UnitTests.Payments;

// The two commands an admin closes a payment with take the same note.
public class ClosePaymentCommandValidatorTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(500)]
    public void Validate_Should_Succeed_WhenTheNoteHas1To500Characters(int length)
    {
        string note = new('x', length);

        Assert.True(Refund(Guid.CreateVersion7(), note).IsValid);
        Assert.True(Accept(Guid.CreateVersion7(), note).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("has\0nul")]
    public void Validate_Should_ReturnError_WhenTheNoteIsMissingOrHasANul(string? note)
    {
        ValidationAssert.HasSingleError(Refund(Guid.CreateVersion7(), note), "Note");
        ValidationAssert.HasSingleError(Accept(Guid.CreateVersion7(), note), "Note");
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenTheNoteIsTooLong()
    {
        string note = new('x', 501);

        ValidationAssert.HasSingleError(Refund(Guid.CreateVersion7(), note), "Note");
        ValidationAssert.HasSingleError(Accept(Guid.CreateVersion7(), note), "Note");
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenThePaymentIdIsEmpty()
    {
        ValidationAssert.HasSingleError(Refund(Guid.Empty, "x"), "Id");
        ValidationAssert.HasSingleError(Accept(Guid.Empty, "x"), "Id");
    }

    private static ValidationResult Refund(Guid id, string? note) =>
        new MarkPaymentRefundedCommandValidator().Validate(new MarkPaymentRefundedCommand(id, note!));

    private static ValidationResult Accept(Guid id, string? note) =>
        new AcceptPaymentCommandValidator().Validate(new AcceptPaymentCommand(id, note!));
}
