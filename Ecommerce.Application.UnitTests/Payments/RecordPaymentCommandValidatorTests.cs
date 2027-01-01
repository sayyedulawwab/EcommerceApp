using Ecommerce.Application.Payments.RecordPayment;
using FluentValidation.Results;

namespace Ecommerce.Application.UnitTests.Payments;

public class RecordPaymentCommandValidatorTests
{
    private static readonly RecordPaymentCommandValidator Validator = new();

    [Fact]
    public void Validate_Should_Succeed_WhenTheReferenceIsOneOfOurs()
    {
        ValidationResult result = Validator.Validate(new RecordPaymentCommand(new string('a', 30)));

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("has\0nul")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123456789")]
    public void Validate_Should_ReturnError_WhenTheReferenceCannotBeOne(string? reference)
    {
        ValidationResult result = Validator.Validate(new RecordPaymentCommand(reference));

        ValidationAssert.HasSingleError(result, nameof(RecordPaymentCommand.Reference));
    }
}
