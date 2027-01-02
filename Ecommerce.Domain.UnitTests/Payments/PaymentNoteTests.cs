using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Payments;

namespace Ecommerce.Domain.UnitTests.Payments;

public class PaymentNoteTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(500)]
    public void Create_Should_KeepTheNote_WhenItHas1To500Characters(int length)
    {
        string text = new('x', length);

        Result<PaymentNote> note = PaymentNote.Create(text);

        Assert.True(note.IsSuccess);
        Assert.Equal(text, note.Value.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("has\0nul")]
    public void Create_Should_Fail_WhenTheNoteIsMissingOrHasANul(string? text)
    {
        Assert.Equal(PaymentNote.Invalid, PaymentNote.Create(text).Error);
    }

    [Fact]
    public void Create_Should_Fail_WhenTheNoteIsTooLong()
    {
        Assert.Equal(PaymentNote.Invalid, PaymentNote.Create(new string('x', 501)).Error);
    }
}
